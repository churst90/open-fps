using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Stills of the three people faults (docs/GRAPHICS.md, stage 7), kept as PNG files in OPENFPS_GRAPHICS_OUT: the heaviest and a thin person through the walk, and the neck and sleeves close up. Not a test of
/// anything: it only draws, and only with the GPU (the lock file ~/.cache/openfps-build/gpu-busy).
/// </summary>
public class PeopleStillsTests(ITestOutputHelper output)
{
    private const int W = 960, H = 640;

    private static TriangleWorld Lawn()
        => new TriangleWorldBuilder(40f).Build(new[]
        {
            SolidSpec.Of(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(40f, 0.1f, 40f),
                new Surface("Grass", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical, SurfaceFlags.None, 0f),
                null),
        }, Array.Empty<SolidSpec>());

    private static Population.Person Extreme(Func<Population.Person, float> key, bool most)
    {
        Population.Person? best = null;
        float at = 0f;
        for (int id = 0; id < 20000; id++)
        {
            var p = Population.Of(id);
            float k = key(p);
            if (best is null || (most ? k > at : k < at)) { best = p; at = k; }
        }
        return best!.Value;
    }

    private void Still(string name, Population.Person person, float? phase, Vector3 eye, Vector3 target)
    {
        var (_, human) = Human.Fit(person);
        var (shape, normals, boneIndices, boneWeights) = Human.DrawnSkinned(human.Standing());
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, boneIndices, boneWeights,
                                                 Human.BoneCount, Human.BoneParts.ToArray());
        var joints = human.PartJoints();
        var pose = phase is { } f
            ? new WorldPicture.Walk(HumanWalk.Parts(BodyPose.Walking(f, Gait.StepLength(1.4f, Gait.LegOf(person.Metres)), HumanWalk.LawHeight(joints)), joints))
            : new WorldPicture.Walk(HumanWalk.Parts(BodyPose.Standing(), joints));
        var bodies = new[] { new WorldPicture.Body(1, shape, Human.Materials, Vector3.Zero, Quaternion.Identity, Ready: ready, Walk: pose) };
        var picture = new WorldPicture { Runner = work => work() };
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Apply(scene, ClientGraphicsSystem.LightAt(12f, 80));
            scene.Sky(new Vector3(0.25f, 0.45f, 0.9f), 4000f);
            scene.ExposureEv100(15f);
            picture.Update(scene, Lawn(), bodies, double.MaxValue);
            scene.Camera(eye, target);
        }, out string error);
        if (rgba == null) { output.WriteLine($"{name}: no picture ({error})"); return; }
        GraphicsForTests.Keep(name, rgba, W, H);
        output.WriteLine($"wrote {name}");
    }

    [GraphicsFact]
    public void Draw_the_faults()
    {
        var heavy = Extreme(p => p.BodyMassIndex, true);
        var thin = Extreme(p => p.BodyMassIndex, false);
        foreach (var (who, p) in new[] { ("heavy", heavy), ("thin", thin) })
            foreach (float phase in new[] { 0f, 0.125f, 0.25f, 0.375f })
                Still($"{who}-walk-{phase:F3}", p, phase, new Vector3(3.2f, p.Metres * 0.5f, 0f), new Vector3(0f, p.Metres * 0.45f, 0f));
        // The neck and the shoulders from the front, close.
        var mid = Population.Of(7);
        Still("neck-front", mid, null, new Vector3(0f, mid.Metres * 0.88f, 1.1f), new Vector3(0f, mid.Metres * 0.85f, 0f));
        Still("sleeve-side", mid, null, new Vector3(1.1f, mid.Metres * 0.75f, 0.2f), new Vector3(0f, mid.Metres * 0.74f, 0f));
    }
}
