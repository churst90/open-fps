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

    private (byte[] Rgba, float Elevation) Draw(string name, float hour, Vector3 eye, Vector3 target, bool car = true)
    {
        var light = ClientGraphicsSystem.LightAt(hour, OpenFPS.Environment.AirLayers.EquinoxDay);
        var bodies = car ? Car("engine:nascar_v8", new(1.95f, 1.3f, 5.1f)) : null;
        var world = Road();
        var picture = new WorldPicture { Runner = work => work() };
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Build(scene, light);
            // OPENFPS_SHADOW="constantBias,normalBias,polyConst,polySlope,near,far,s0,s1,s2,stable,lispsm" for trials.
            if (System.Environment.GetEnvironmentVariable("OPENFPS_SHADOW") is { Length: > 0 } t)
            {
                var v = t.Split(',').Select(x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                scene.SunShadowTuning(v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9] != 0, v[10] != 0);
            }
            picture.Update(scene, world, bodies, double.MaxValue);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(name, rgba!, W, H);
        return (rgba!, MathF.Asin(light.SunTo.Y) * 180f / MathF.PI);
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

    [GraphicsFact]
    public void Measure()
    {
        Report("--- " + (System.Environment.GetEnvironmentVariable("OPENFPS_SHADOW") ?? "defaults"));
        foreach (float hour in new[] { 12f, 15f, 17f })
        {
            // Sun-side gap: along x from the car's east flank outward at z = 0, the road's luma every 0.25 m.
            var eye = new Vector3(5f, 9f, -9f);
            var target = new Vector3(2f, 0f, 0f);
            var (rgba, el) = Draw($"carshadow-h{hour}-high", hour, eye, target);
            Report($"hour {hour} sun {el:F1} deg, road east of the car at z=0, x 0.5..6.5 every 0.25 m:");
            Report("  " + Profile(rgba, eye, target, new Vector3(0.5f, 0f, 0f), new Vector3(6.5f, 0f, 0f), 24));
            // Under the car: from the end, 10 cm over the road, looking along the car, the road at x=0 from z=-6 to 6.
            var low = new Vector3(0f, 0.1f, -9f);
            var lowTarget = new Vector3(0f, 0.1f, 0f);
            var (rgba2, _) = Draw($"carshadow-h{hour}-end", hour, low, lowTarget);
            Report("  end on, road at x=0, z -6..6 every 0.5 m: " + Profile(rgba2, low, lowTarget, new Vector3(0f, 0f, -6f), new Vector3(0f, 0f, 6f), 24));
        }
    }
}
