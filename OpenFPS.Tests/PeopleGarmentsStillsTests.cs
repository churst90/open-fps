using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// Stills of the fitted coat, skirt and hood (docs/GRAPHICS.md, stage 7, step 3, step 6), kept as PNG files in
/// OPENFPS_GRAPHICS_OUT: ten people at 6 m at noon on a 3 C dry day and a 14 C rainy day, each garment close at 1.2 m
/// from front, side and back, aimed at the garment from the body's own joint heights (the hood on head and
/// shoulders), and one walking person at the LOD 0 to 1 and 1 to 2 switch distances. They need the GPU (the lock
/// file ~/.cache/openfps-build/gpu-busy) and skip here.
/// </summary>
public class PeopleGarmentsStillsTests(ITestOutputHelper output)
{
    private static TriangleWorld Lawn()
        => new TriangleWorldBuilder(40f).Build(new[]
        {
            SolidSpec.Of(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(40f, 0.1f, 40f),
                new Surface("Concrete", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical, SurfaceFlags.None, 0f),
                null),
        }, Array.Empty<SolidSpec>());

    private static readonly Wardrobe.Weather Winter = new(3f, 0f);
    private static readonly Wardrobe.Weather Rain = new(14f, 3f);
    private static readonly Wardrobe.Weather Summer = new(29f, 0f);

    private static int Find(Wardrobe.Weather weather, Func<Wardrobe.Outfit, bool> want)
    {
        for (int id = 0; id < 20000; id++)
            if (want(Wardrobe.Of(id, weather))) return id;
        throw new InvalidOperationException("no id matches the outfit rule");
    }

    private static WorldPicture.Body Person(int slot, int id, float x, Wardrobe.Weather weather, int level = 0, float phase = 0f)
    {
        var body = Crowd.Make(id, PeopleLevels.Levels, weather);
        var ready = level == 0 ? body.Ready : body.Reduced![level - 1];
        var joints = body.Joints!;
        var walking = phase == 0f
            ? BodyPose.Standing()
            : BodyPose.Walking(phase, Gait.StepLength(1.4f, Gait.LegOf(body.Person.Metres)), HumanWalk.LawHeight(joints));
        var walk = new WorldPicture.Walk(HumanWalk.Parts(walking, joints));
        return new WorldPicture.Body(slot, body.Shape, Human.Materials, new Vector3(x, 0f, 0f), Quaternion.Identity, Ready: ready, Walk: walk);
    }

    private byte[]? Still(string name, uint w, uint h, WorldPicture.Body[] bodies, Vector3 eye, Vector3 target, float fov)
    {
        var picture = new WorldPicture { Runner = work => work() };
        byte[]? rgba = Renderer.Picture(w, h, scene =>
        {
            var light = ClientGraphicsSystem.LightAt(12f, 80);
            ClientGraphicsSystem.Apply(scene, light);
            float el = 45f * MathF.PI / 180f;
            scene.Sun(-new Vector3(0.5f * MathF.Cos(el), MathF.Sin(el), MathF.Cos(el) * 0.707f), (float)light.Lux, light.Color);
            scene.Sky(new Vector3(0.25f, 0.45f, 0.9f), 4000f);
            scene.ExposureEv100(15f);
            picture.Update(scene, Lawn(), bodies, double.MaxValue);
            scene.Camera(eye, target, fov);
        }, out string error);
        if (rgba == null) { output.WriteLine($"{name}: no picture ({error})"); return null; }
        GraphicsForTests.Keep(name, rgba, (int)w, (int)h);
        output.WriteLine($"wrote {name}");
        return rgba;
    }

    [GraphicsFact]
    public void Draw_the_rows_and_close_views()
    {
        foreach (var (name, weather) in new[] { ("winter", Winter), ("rain", Rain) })
        {
            var bodies = Enumerable.Range(0, 10).Select(i => Person(i + 1, 30 + i, (i - 4.5f) * 0.9f, weather)).ToArray();
            Still($"garments-{name}-row", 1600u, 520u, bodies, new Vector3(0f, 1.3f, 6f), new Vector3(0f, 0.95f, 0f), 62f);
        }

        var coat = (Find(Winter, o => o.WantsCoat), Winter);
        var skirt = (Find(Summer, o => o.WantsSkirt && !o.RainLayer), Summer);
        var hood = (Find(Rain, o => o.WantsHood && !o.WantsSkirt), Rain);
        foreach (var (tag, id, weather) in new[] { ("coat", coat.Item1, coat.Item2), ("skirt", skirt.Item1, skirt.Item2), ("hood", hood.Item1, hood.Item2) })
        {
            var body = new[] { Person(1, id, 0f, weather) };
            var (_, human) = Human.Fit(Population.Of(id));
            var joints = human.PartJoints();
            var d = Human.Data.Value;
            float shoulders = (joints[3].Y + joints[4].Y) * 0.5f;
            float hips = joints[0].Y;
            float knees = (joints[9].Y + joints[10].Y) * 0.5f;
            float ankles = (human.Heads[d.Named("foot_l")].Y + human.Heads[d.Named("foot_r")].Y) * 0.5f;
            // Aim at the garment from the body's own joints: the robe shoulder to ankle, the skirt hip to knee, the hood crown to shoulder.
            float y = tag switch
            {
                "hood" => (shoulders + human.Height) * 0.5f,
                "skirt" => (hips + knees) * 0.5f,
                _ => (shoulders + ankles) * 0.5f,
            };
            Still($"garments-close-{tag}-front", 800u, 1000u, body, new Vector3(0f, y, 1.2f), new Vector3(0f, y, 0f), 40f);
            Still($"garments-close-{tag}-side", 800u, 1000u, body, new Vector3(1.2f, y, 0f), new Vector3(0f, y, 0f), 40f);
            Still($"garments-close-{tag}-back", 800u, 1000u, body, new Vector3(0f, y, -1.2f), new Vector3(0f, y, 0f), 40f);
        }
    }

    [GraphicsFact]
    public void Draw_a_walker_at_the_switch_distances()
    {
        var (id, weather) = (Find(Winter, o => o.WantsCoat), Winter);
        var levels = PeopleLevels.Levels;
        float height = Population.Of(id).Metres;
        int first1 = -1, first2 = -1;
        for (float d = 2f; d < 150f; d += 0.25f)
        {
            int l = PeopleLod.ChooseForScreen(levels, height, d, Crowd.FovDegrees, 640);
            if (l >= 1 && first1 < 0) first1 = (int)MathF.Round(d * 100f);
            if (l >= 2 && first2 < 0) { first2 = (int)MathF.Round(d * 100f); break; }
        }
        foreach (var (edge, levelsAround, tag) in new[] { (first1, new[] { 0, 1 }, "1"), (first2, new[] { 1, 2 }, "2") })
        {
            if (edge < 0) continue;
            foreach (int level in levelsAround)
            {
                float d = edge / 100f;
                var bodies = new[] { Person(1, id, 0f, weather, level, 0.35f) };
                Still($"garments-walk-lod{level}-switch{tag}", 800u, 800u, bodies,
                      new Vector3(d, height * 0.55f, 0f), new Vector3(0f, height * 0.5f, 0f), Crowd.FovDegrees);
            }
        }
    }
}
