using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Stills of people in skin and cloth (docs/GRAPHICS.md, stage 7, step 3), kept as PNG files in OPENFPS_GRAPHICS_OUT: a
/// row of ten at 6 m at noon and at night under a lamp, one person a skin anchor, a face close up, and the reduced levels
/// against the full body. Each is drawn flat (the cards' colours, as before) and dressed. Not a test of anything: it only
/// draws, and only with the GPU (the lock file ~/.cache/openfps-build/gpu-busy).
/// </summary>
public class PeopleLookStillsTests(ITestOutputHelper output)
{
    private static TriangleWorld Lawn()
        => new TriangleWorldBuilder(40f).Build(new[]
        {
            SolidSpec.Of(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(40f, 0.1f, 40f),
                new Surface("Concrete", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical, SurfaceFlags.None, 0f),
                null),
        }, Array.Empty<SolidSpec>());

    private static WorldPicture.Body Person(int slot, int id, float x, PeopleLook.Dress? dress, int level = 0)
    {
        var person = Population.Of(id);
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        var (shape, normals, bi, bw) = level == 0 ? Human.DrawnSkinned(standing) : PeopleLod.DrawnSkinned(standing, PeopleLevels.Levels[level - 1]);
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, bi, bw, Human.BoneCount, Human.BoneParts.ToArray());
        if (dress is { } d) ready = ready.Dressed(d);
        var walk = new WorldPicture.Walk(HumanWalk.Parts(BodyPose.Standing(), human.PartJoints()));
        return new WorldPicture.Body(slot, shape, Human.Materials, new Vector3(x, 0f, 0f), Quaternion.Identity, Ready: ready, Walk: walk);
    }

    private void Still(string name, uint w, uint h, bool night, WorldPicture.Body[] bodies, Vector3 eye, Vector3 target, float fov)
    {
        var picture = new WorldPicture { Runner = work => work() };
        byte[]? rgba = Renderer.Picture(w, h, scene =>
        {
            ClientGraphicsSystem.Apply(scene, ClientGraphicsSystem.LightAt(night ? 23f : 12f, 80));
            scene.Sky(night ? new Vector3(0.01f, 0.015f, 0.04f) : new Vector3(0.25f, 0.45f, 0.9f), night ? 5f : 4000f);
            scene.ExposureEv100(night ? 4f : 15f);
            if (night) scene.Spot(0, new Vector3(0f, 4.6f, 1.5f), new Vector3(0f, -1f, 0f), 800f, 0.9f, 1.2f, 30f, new Vector3(1f, 0.82f, 0.55f));
            picture.Update(scene, Lawn(), bodies, double.MaxValue);
            scene.Camera(eye, target, fov);
        }, out string error);
        if (rgba == null) { output.WriteLine($"{name}: no picture ({error})"); return; }
        GraphicsForTests.Keep(name, rgba, (int)w, (int)h);
        output.WriteLine($"wrote {name}");
    }

    [GraphicsFact]
    public void Draw_the_rows()
    {
        foreach (bool night in new[] { false, true })
            foreach (bool dressed in new[] { false, true })
            {
                var bodies = Enumerable.Range(0, 10).Select(i => Person(i + 1, 20 + i, (i - 4.5f) * 0.9f, dressed ? PeopleLook.Of(20 + i) : null)).ToArray();
                Still($"look-row-{(night ? "night" : "noon")}-{(dressed ? "dressed" : "flat")}", 1600u, 520u, night, bodies,
                      new Vector3(0f, 1.3f, 6f), new Vector3(0f, 0.95f, 0f), 62f);
            }
    }

    [GraphicsFact]
    public void Draw_the_anchors()
    {
        for (int k = 0; k < 6; k++)
        {
            var skin = PeopleLook.SkinAt(k / 5f, 0f);
            var dress = new PeopleLook.Dress(skin, PeopleLook.ClothOf(new Vector3(0.20f, 0.20f, 0.20f)), PeopleLook.ClothOf(new Vector3(0.040f, 0.080f, 0.180f)));
            foreach (bool night in new[] { false, true })
            {
                var body = Person(1, 7, 0f, dress);
                Still($"look-anchor{k + 1}-{(night ? "night" : "noon")}", 480u, 640u, night, new[] { body },
                      new Vector3(0f, 1.45f, 2.6f), new Vector3(0f, 1.0f, 0f), 45f);
            }
        }
        // Close, the face and the shoulder, where skin and cloth meet.
        foreach (bool dressed in new[] { false, true })
            Still($"look-close-{(dressed ? "dressed" : "flat")}", 800u, 640u, false,
                  new[] { Person(1, 7, 0f, dressed ? PeopleLook.Of(7) : null) }, new Vector3(0.5f, 1.55f, 1.1f), new Vector3(0f, 1.5f, 0f), 40f);
    }

    [GraphicsFact]
    public void Draw_the_levels()
    {
        foreach (int level in new[] { 0, 1, 2 })
            Still($"look-lod{level}", 400u, 560u, false, new[] { Person(1, 7, 0f, PeopleLook.Of(7), level) },
                  new Vector3(0f, 1.0f, 6f), new Vector3(0f, 0.9f, 0f), 30f);
    }
}
