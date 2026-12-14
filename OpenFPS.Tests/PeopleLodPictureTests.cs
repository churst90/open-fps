using System.Diagnostics;
using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The reduced people as drawn (docs/GRAPHICS.md, stage 9): a person at a distance drawn at the level the rule gives is
/// the same picture as the full skin to within a small share of the pixels, and the drawing path draws the rule's level.
/// The picture tests need the GPU and its lock file (~/.cache/openfps-build/gpu-busy); the path test needs neither.
/// </summary>
public class PeopleLodPictureTests(ITestOutputHelper output)
{
    private const int W = 960, H = 640;

    private static TriangleWorld Lawn()
        => new TriangleWorldBuilder(200f).Build(new[]
        {
            SolidSpec.Of(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(200f, 0.1f, 200f),
                new Surface("Grass", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical, SurfaceFlags.None, 0f),
                null),
        }, Array.Empty<SolidSpec>());

    private static Crowd.Body Body(Population.Person person)
    {
        // Made in place: the levels build once for the process (seconds), the body once here.
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        var (shape, normals, bi, bw) = Human.DrawnSkinned(standing);
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, bi, bw, Human.BoneCount, Human.BoneParts.ToArray());
        return new Crowd.Body(shape, ready, person, human.PartJoints());
    }

    private static byte[]? Still(Population.Person person, int level, float distance, float phase, string name, out string error)
    {
        var (_, human) = Human.Fit(person);
        var standing = human.Standing();
        var (shape, normals, bi, bw) = level == 0 ? Human.DrawnSkinned(standing) : PeopleLod.DrawnSkinned(standing, PeopleLevels.Levels[level - 1]);
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, bi, bw, Human.BoneCount, Human.BoneParts.ToArray());
        var joints = human.PartJoints();
        var walk = new WorldPicture.Walk(HumanWalk.Parts(
            BodyPose.Walking(phase, Gait.StepLength(1.4f, Gait.LegOf(person.Metres)), HumanWalk.LawHeight(joints)), joints));
        var bodies = new[] { new WorldPicture.Body(1, shape, Human.Materials, Vector3.Zero, Quaternion.Identity, Ready: ready, Walk: walk) };
        var picture = new WorldPicture { Runner = work => work() };
        var rgba = Renderer.Picture(W, H, scene =>
        {
            ClientGraphicsSystem.Apply(scene, ClientGraphicsSystem.LightAt(12f, 80));
            scene.Sky(new Vector3(0.25f, 0.45f, 0.9f), 4000f);
            scene.ExposureEv100(15f);
            picture.Update(scene, Lawn(), bodies, double.MaxValue);
            scene.Camera(new Vector3(distance, person.Metres * 0.55f, 0f), new Vector3(0f, person.Metres * 0.5f, 0f), Crowd.FovDegrees);
        }, out error);
        if (rgba != null) GraphicsForTests.Keep(name, rgba, W, H);
        return rgba;
    }

    // The share of the frame's pixels that differ by more than a visible step (summed over the colour channels).
    private static double Differing(byte[] a, byte[] b, out int person)
    {
        int differ = 0; person = 0;
        for (int i = 0; i < a.Length; i += 4)
        {
            int d = Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]);
            if (d > 24) differ++;
        }
        return differ / (double)(a.Length / 4);
    }

    // Measured 2026-12-14: the worst of twelve cases differed in 0.013 % of the frame (0.00013); the bound is three times that.
    private const double BoundShare = 0.0004;

    [GraphicsFact]
    public void A_person_at_a_distance_at_the_rules_level_is_the_same_picture()
    {
        var levels = PeopleLevels.Levels;
        foreach (var (who, person) in new[] { ("mid", Population.Of(7)), ("heavy", new Population.Person(true, 50f, 1.88f, 145f, 1.35f, 0.43f)),
                                              ("short", new Population.Person(false, 45f, 1.51f, 45f, 0.75f, 0.255f)) })
            foreach (float distance in new[] { 25f, 70f })
                foreach (float phase in new[] { 0f, 0.3f })
                {
                    int level = PeopleLod.ChooseForScreen(levels, person.Metres, distance, Crowd.FovDegrees, H);
                    Assert.True(level >= 1, $"{who} at {distance} m should be reduced");
                    var full = Still(person, 0, distance, phase, $"lod-{who}-{distance:F0}m-{phase:F1}-level0", out string e0);
                    var reduced = Still(person, level, distance, phase, $"lod-{who}-{distance:F0}m-{phase:F1}-level{level}", out string e1);
                    if (full == null || reduced == null) { output.WriteLine($"no picture ({e0}{e1})"); return; }
                    double share = Differing(full, reduced, out _);
                    output.WriteLine($"{who} {distance:F0} m phase {phase:F1}: level {level}, {share * 100:F4} % of the frame differs");
                    Assert.True(share <= BoundShare, $"{who} {distance} m: {share:P4} of the frame differs at level {level}");
                }
    }

    [Fact]
    public void The_drawing_path_draws_the_level_the_rule_gives()
    {
        var levels = PeopleLevels.Levels;
        var crowd = new Crowd { Runner = work => work(), LevelBuild = () => PeopleLevels.Levels };
        crowd.Round();
        Assert.Null(crowd.Of(11, 5f));
        crowd.Round();
        Assert.NotNull(crowd.Levels);
        var body = crowd.Of(11, 5f);
        Assert.NotNull(body);
        Assert.NotNull(body!.Reduced);
        Assert.Equal(levels.Count, body.Reduced!.Length);
        float height = body.Person.Metres;
        int last = 0;
        // Out and back over the switching distances: each frame draws the rule's level, held by its dead band.
        foreach (float distance in new[] { 3f, 10f, 20f, 22f, 25f, 40f, 63f, 66f, 80f, 120f, 80f, 66f, 63f, 40f, 25f, 22f, 20f, 10f, 3f })
        {
            int expect = PeopleLod.ChooseForScreen(levels, height, distance, Crowd.FovDegrees, 1600, last);
            var drawn = crowd.Draw(11, body, distance, 1600);
            Assert.Equal(expect, crowd.LevelOf(11));
            Assert.Same(expect == 0 ? body.Ready : body.Reduced[expect - 1], drawn);
            int triangles = expect == 0 ? body.Ready.Triangles : levels[expect - 1].Triangles;
            Assert.Equal(triangles, drawn.Triangles);
            last = expect;
        }
        Assert.Equal(0, last);
        // No picture height yet (the first frames) is the full skin, and so is the lab's switch.
        Assert.Same(body.Ready, crowd.Draw(11, body, 120f, 0));
    }

    [Fact]
    public void A_person_at_the_switching_distance_does_not_flicker()
    {
        var levels = PeopleLevels.Levels;
        var crowd = new Crowd { Runner = work => work(), LevelBuild = () => PeopleLevels.Levels };
        crowd.Round(); crowd.Of(5, 5f); crowd.Round();
        var body = crowd.Of(5, 5f)!;
        int switches = 0, now = 0;
        // A walker's distance wobbling a metre either side of the level 1 switch 30 times.
        float edge = 1f;
        while (edge < 200f && PeopleLod.ChooseForScreen(levels, body.Person.Metres, edge, Crowd.FovDegrees, 1600) < 1) edge += 0.1f;
        for (int i = 0; i < 60; i++)
        {
            crowd.Draw(5, body, edge + (i % 2 == 0 ? 0.3f : -0.3f), 1600);
            if (crowd.LevelOf(5) != now) { switches++; now = crowd.LevelOf(5); }
        }
        output.WriteLine($"switch at {edge:F1} m: {switches} switches in 60 frames of a 0.6 m wobble");
        Assert.True(switches <= 1);
    }

    [Fact]
    public void Bodies_are_made_and_drawn_before_the_levels_exist_and_remade_after()
    {
        var release = new ManualResetEventSlim();
        var crowd = new Crowd
        {
            Runner = work => work(),
            LevelRunner = work => new Thread(() => work()) { IsBackground = true }.Start(),
            LevelBuild = () => { release.Wait(); return PeopleLevels.Levels; },
        };
        crowd.Round(); crowd.Of(21, 8f); crowd.Round();
        var early = crowd.Of(21, 8f);
        Assert.NotNull(early);
        Assert.Null(early!.Reduced);
        Assert.Null(crowd.Levels);
        // Drawn at the full skin, and drawn again and again while the build waits.
        for (int i = 0; i < 5; i++) { crowd.Round(); crowd.Of(21, 80f); Assert.Same(early.Ready, crowd.Draw(21, early, 80f, 1600)); }
        release.Set();
        var wait = Stopwatch.StartNew();
        while (crowd.Levels == null && wait.Elapsed.TotalSeconds < 120) Thread.Sleep(20);
        Assert.NotNull(crowd.Levels);
        // The old body draws until the new one is made; then the new one draws the rule's level.
        crowd.Round(); crowd.Of(21, 80f);
        var later = crowd.Of(21, 80f)!;
        Assert.NotNull(later.Reduced);
        Assert.NotSame(early, later);
        int expect = PeopleLod.ChooseForScreen(crowd.Levels!, later.Person.Metres, 80f, Crowd.FovDegrees, 1600);
        Assert.True(expect >= 1);
        Assert.Same(later.Reduced![expect - 1], crowd.Draw(21, later, 80f, 1600));
    }
}
