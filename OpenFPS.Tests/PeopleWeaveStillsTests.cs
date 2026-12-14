using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The weave on people's clothes (docs/GRAPHICS.md, stage 7, step 3, step 2): stills kept in OPENFPS_GRAPHICS_OUT of one
/// person close (1.2 m), at 6 m at noon with the sun behind the camera, and at night under a lamp, at each level of
/// detail; a slow camera step to look for shimmer; each weave of the atlas on a square of cloth close up. One test
/// checks what can be checked without an eye: the weave keeps the dye's colour, and it is there close and gone far. They
/// need the GPU (the lock file ~/.cache/openfps-build/gpu-busy).
/// </summary>
public class PeopleWeaveStillsTests(ITestOutputHelper output)
{
    private static TriangleWorld Lawn()
        => new TriangleWorldBuilder(40f).Build(new[]
        {
            SolidSpec.Of(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(40f, 0.1f, 40f),
                new Surface("Concrete", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical, SurfaceFlags.None, 0f),
                null),
        }, Array.Empty<SolidSpec>());

    private static WorldPicture.Body Person(int id, int level)
    {
        var person = Population.Of(id);
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        var (shape, normals, bi, bw) = level == 0 ? Human.DrawnSkinned(standing) : PeopleLod.DrawnSkinned(standing, PeopleLevels.Levels[level - 1]);
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, bi, bw, Human.BoneCount, Human.BoneParts.ToArray())
            .Dressed(PeopleLook.Of(id));
        var walk = new WorldPicture.Walk(HumanWalk.Parts(BodyPose.Standing(), human.PartJoints()));
        return new WorldPicture.Body(1, shape, Human.Materials, Vector3.Zero, Quaternion.Identity, Ready: ready, Walk: walk);
    }

    // The sun behind the camera, 45 degrees up and 45 to the side; or a lamp over the person's head at night.
    private byte[]? Draw(string name, uint w, uint h, bool night, WorldPicture.Body[] bodies, Vector3 eye, Vector3 target, float fov,
                         Action<Scene>? extra = null, bool keep = true)
    {
        var picture = new WorldPicture { Runner = work => work() };
        byte[]? rgba = Renderer.Picture(w, h, scene =>
        {
            var light = ClientGraphicsSystem.LightAt(night ? 23f : 12f, 80);
            ClientGraphicsSystem.Apply(scene, light);
            if (!night)
            {
                float el = 45f * MathF.PI / 180f, az = 45f * MathF.PI / 180f;
                scene.Sun(-new Vector3(MathF.Sin(az) * MathF.Cos(el), MathF.Sin(el), MathF.Cos(az) * MathF.Cos(el)), (float)light.Lux, light.Color);
            }
            scene.Sky(night ? new Vector3(0.01f, 0.015f, 0.04f) : new Vector3(0.25f, 0.45f, 0.9f), night ? 5f : 4000f);
            scene.ExposureEv100(night ? 4f : 15f);
            if (night) scene.Spot(0, new Vector3(0.5f, 3.2f, 1.4f), new Vector3(-0.15f, -1f, -0.3f), 800f, 0.9f, 1.2f, 30f, new Vector3(1f, 0.82f, 0.55f));
            picture.Update(scene, Lawn(), bodies, double.MaxValue);
            extra?.Invoke(scene);
            scene.Camera(eye, target, fov);
        }, out string error);
        if (rgba == null) { output.WriteLine($"{name}: no picture ({error})"); return null; }
        if (keep) GraphicsForTests.Keep(name, rgba, (int)w, (int)h);
        output.WriteLine($"wrote {name}");
        return rgba;
    }

    [GraphicsFact]
    public void Draw_the_person()
    {
        const int id = 7;
        foreach (int level in new[] { 0, 1, 2 })
        {
            var bodies = new[] { Person(id, level) };
            Draw($"weave-close-lod{level}", 800u, 800u, false, bodies, new Vector3(0.45f, 1.25f, 1.2f), new Vector3(0f, 1.2f, 0f), 40f);
            Draw($"weave-6m-lod{level}", 640u, 800u, false, bodies, new Vector3(0f, 1.3f, 6f), new Vector3(0f, 0.95f, 0f), 30f);
            Draw($"weave-night-lod{level}", 800u, 800u, true, bodies, new Vector3(0.45f, 1.25f, 1.2f), new Vector3(0f, 1.2f, 0f), 40f);
        }
        // The legs, close: denim twill on the bottoms.
        Draw("weave-legs-close", 800u, 800u, false, new[] { Person(id, 0) }, new Vector3(0.4f, 0.6f, 0.9f), new Vector3(0f, 0.55f, 0f), 40f);
    }

    /// <summary>A slow camera step (one centimetre a frame, six frames) at 6 m and at 1.2 m: the mean change from frame
    /// to frame is written out, to be compared with the same step on a library without the weave.</summary>
    [GraphicsFact]
    public void Draw_a_slow_step()
    {
        var bodies = new[] { Person(7, 0) };
        foreach (var (tag, z, fov) in new[] { ("6m", 6f, 30f), ("1m2", 1.2f, 40f) })
        {
            byte[]? last = null;
            for (int f = 0; f < 6; f++)
            {
                var eye = new Vector3(0.45f * (z < 2f ? 1f : 0f) + 0.01f * f, 1.25f, z);
                var now = Draw($"weave-step-{tag}-{f}", 400u, 400u, false, bodies, eye, new Vector3(0f, z < 2f ? 1.2f : 0.95f, 0f), fov, keep: f == 0 || f == 5);
                if (now != null && last != null)
                {
                    double sum = 0;
                    for (int i = 0; i < now.Length; i++) if (i % 4 != 3) sum += Math.Abs(now[i] - last[i]);
                    output.WriteLine($"step {tag} frame {f}: mean change {sum / (now.Length * 0.75):F3} of 255");
                }
                last = now;
            }
        }
    }

    // A square of cloth of a weave, 12 cm across, facing the camera: its mean colour and how much it varies.
    private (double mean, double deviation) Cloth(string name, int layer, float strength, float distance, bool keep)
    {
        var rgba = Draw(name, 400u, 400u, false, Array.Empty<WorldPicture.Body>(), new Vector3(0f, 1f, distance), new Vector3(0f, 1f, 0f), 20f,
            scene =>
            {
                float r = 0.17f * distance;   // 6 cm at 0.35 m; the square fills the same part of the picture at any distance
                var corners = new[] { new Vector3(-r, 1f - r, 0f), new Vector3(r, 1f - r, 0f), new Vector3(r, 1f + r, 0f), new Vector3(-r, 1f + r, 0f) };
                int mesh = scene.Mesh(corners, Enumerable.Repeat(Vector3.UnitZ, 4).ToArray(), new[] { 0, 1, 2, 0, 2, 3 }, new Vector3(0.2f), 1f, 0f);
                if (!scene.Person(mesh, true, new Vector3(0.20f, 0.20f, 0.20f), 0.85f, new Vector3(0.1f), 0.15f)) return;
                scene.Weave(mesh, layer, strength, 0f);
            }, keep);
        Assert.NotNull(rgba);
        // The middle fifth of the picture is all cloth.
        var values = new List<double>();
        for (int y = 160; y < 240; y++)
            for (int x = 160; x < 240; x++) values.Add(rgba![(y * 400 + x) * 4 + 1]);
        double mean = values.Average();
        return (mean, Math.Sqrt(values.Average(v => (v - mean) * (v - mean))));
    }

    [GraphicsFact]
    public void Draw_each_weave_on_cloth()
    {
        string[] names = { "jersey", "twill", "plain", "wool" };
        for (int l = 0; l < 4; l++)
        {
            var (m, d) = Cloth($"weave-cloth-{names[l]}-near", l, 1f, 0.35f, true);
            output.WriteLine($"{names[l]} at 0.35 m: mean {m:F1}, deviation {d:F2}");
            Cloth($"weave-cloth-{names[l]}-flat", l, 0f, 0.35f, true);
        }
    }

    [GraphicsFact]
    public void The_weave_keeps_the_dye_and_is_gone_far_off()
    {
        for (int l = 0; l < 4; l++)
        {
            var (flat, flatDeviation) = Cloth($"w-flat{l}", l, 0f, 0.35f, false);
            var (woven, wovenDeviation) = Cloth($"w-near{l}", l, 1f, 0.35f, false);
            var (far, farDeviation) = Cloth($"w-far{l}", l, 1f, 30f, false);
            var (farFlat, _) = Cloth($"w-farflat{l}", l, 0f, 30f, false);
            output.WriteLine($"layer {l}: flat {flat:F1}, woven {woven:F1} (deviation {wovenDeviation:F2} against {flatDeviation:F2}); far {far:F1} against {farFlat:F1} (deviation {farDeviation:F2})");
            Assert.True(Math.Abs(woven - flat) < 0.12 * flat + 3, $"layer {l}: the weave moved the colour from {flat} to {woven}");
            // Plain weave's threads are 0.25 mm apart: under a pixel at 0.35 m, so its mips have already averaged it away there.
            if (l != 2) Assert.True(wovenDeviation > flatDeviation + 1.0, $"layer {l}: no weave to be seen close ({wovenDeviation} against {flatDeviation})");
            Assert.True(Math.Abs(far - farFlat) < 0.05 * farFlat + 2, $"layer {l}: far off the weave changed the colour from {farFlat} to {far}");
        }
    }
}
