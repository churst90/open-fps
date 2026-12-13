using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The drawn walk in a picture (docs/GRAPHICS.md, stage 7 step 2): a walker side on at a quarter of its stride has its
/// feet about a step apart with the ground between them, and a still body drawn through the skinned path is the
/// standing picture of step 1 to within the dither.
/// </summary>
public class HumanPictureTests(ITestOutputHelper output)
{
    private const int W = 480, H = 320;
    private const double FovDegrees = 60.0;

    private static TriangleWorld Lawn()
        => new TriangleWorldBuilder(40f).Build(new[]
        {
            SolidSpec.Of(1, new Vector3(0f, -0.05f, 0f), Quaternion.Identity, new Vector3(40f, 0.1f, 40f),
                new Surface("Grass", new Construction(Vector3.One, new WallBuild(0f, 0f, 0)), GeometryLayers.Physical, SurfaceFlags.None, 0f),
                null),
        }, Array.Empty<SolidSpec>());

    private static byte[] Draw(bool walk, bool skinned, bool withBody, out string error)
    {
        var person = Population.Of(7);
        var (_, human) = Human.Fit(person);
        var bind = human.Standing();
        var (shape, normals, boneIndices, boneWeights) = Human.DrawnSkinned(bind);
        WorldPicture.Ready ready;
        WorldPicture.Walk? pose = null;
        if (skinned)
        {
            ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, boneIndices, boneWeights,
                                                 Human.BoneCount, Human.BoneParts.ToArray());
            if (walk)
            {
                float step = Gait.StepLength(1.4f);
                var walking = BodyPose.Walking(0.25f, step, HumanWalk.LawHeight(human.PartJoints()));
                pose = new WorldPicture.Walk(HumanWalk.Parts(walking, human.PartJoints()));
            }
            else pose = new WorldPicture.Walk(HumanWalk.Parts(BodyPose.Standing(), human.PartJoints()));
        }
        else ready = WorldPicture.Ready.Of(shape, normals, Human.Materials);

        var bodies = withBody
            ? new[] { new WorldPicture.Body(1, shape, Human.Materials, Vector3.Zero, Quaternion.Identity, Ready: ready, Walk: pose) }
            : Array.Empty<WorldPicture.Body>();
        var picture = new WorldPicture { Runner = work => work() };
        Vector3 eye = new(3.2f, 0.9f, 0f), target = new(0f, 0.82f, 0f);
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            var light = ClientGraphicsSystem.LightAt(12f, 80);
            ClientGraphicsSystem.Apply(scene, light);
            scene.Sky(new Vector3(0.25f, 0.45f, 0.9f), 4000f);
            scene.ExposureEv100(15f);
            picture.Update(scene, Lawn(), bodies, double.MaxValue);
            scene.Camera(eye, target);
        }, out error);
        if (rgba == null) return Array.Empty<byte>();
        return rgba;
    }

    private static Vector3 At(byte[] rgba, int x, int y)
    {
        int i = (y * W + x) * 4;
        return new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    // A pixel the body drew over the ground: it differs from the same pixel with no body, and is not only darker, as
    // the body's shadow on the grass is (the shadow lowers every channel; the shoes and trousers raise one).
    private static bool IsBody(byte[] with, byte[] without, int x, int y)
    {
        var d = At(with, x, y) - At(without, x, y);
        return MathF.Abs(d.X) + MathF.Abs(d.Y) + MathF.Abs(d.Z) > 12f && (d.X > 8f || d.Y > 8f || d.Z > 8f);
    }

    private static float Difference(Vector3 a, Vector3 b) => MathF.Abs(a.X - b.X) + MathF.Abs(a.Y - b.Y) + MathF.Abs(a.Z - b.Z);

    [GraphicsFact]
    public void A_walker_side_on_has_its_feet_a_step_apart_with_the_ground_between_them()
    {
        byte[] walker = Draw(walk: true, skinned: true, withBody: true, out string error);
        Assert.True(walker.Length > 0, error);
        byte[] empty = Draw(walk: true, skinned: true, withBody: false, out error);
        Assert.True(empty.Length > 0, error);
        GraphicsForTests.Keep("stage7-walker-side-on", walker, W, H);
        GraphicsForTests.Keep("stage7-walker-side-on-ground", empty, W, H);

        // The body's pixels are the ones drawn over the ground: only the feet change in the bottom rows.
        int lowest = -1;
        for (int y = H - 1; y >= 0 && lowest < 0; y--)
            for (int x = 0; x < W; x++)
                if (IsBody(walker, empty, x, y)) { lowest = y; break; }
        Assert.True(lowest > H / 2, $"the feet are in the lower half of the picture: lowest body row {lowest}");

        // Contiguous columns of body a few rows above the sole: each foot's own patch, the ground between them.
        int band = Math.Max(2, (H - lowest) / 3);
        var columns = new bool[W];
        for (int y = lowest - band; y <= lowest; y++)
            for (int x = 0; x < W; x++)
                if (IsBody(walker, empty, x, y)) columns[x] = true;
        var patches = new List<(int From, int To)>();
        for (int x = 0; x < W; x++)
        {
            if (!columns[x]) continue;
            int from = x;
            while (x + 1 < W && columns[x + 1]) x++;
            if (x - from >= 1) patches.Add((from, x));
        }
        Assert.True(patches.Count >= 2, $"two feet, found {patches.Count} patches on the bottom rows");
        var left = patches[0];
        var right = patches[^1];
        float focal = (float)(H / 2.0 / Math.Tan(FovDegrees * Math.PI / 360.0));
        float step = Gait.StepLength(1.4f);
        float apart = (right.From + right.To - left.From - left.To) / 2f * 3.2f / focal;
        // The patches are what touches the ground: the front foot's heel (toes up) and the rear foot's toes (heel up), so
        // they come closer than the ankles, which are 0.925 of a step apart (HumanWalkTests). Measured 0.54 m of 0.68.
        output.WriteLine($"feet patches {apart:F3} m apart, the step {step:F3} m");
        Assert.InRange(apart, step * 0.7f, step * 1.2f);

        // Between the feet the ground still shows, in the sun or in the body's shadow, but never as body; and each foot's
        // own pixels are body, not ground.
        int between = (left.To + right.From) / 2;
        Assert.False(IsBody(walker, empty, between, lowest - 2),
                     $"the ground between the feet is not body: {At(walker, between, lowest - 2)} against {At(empty, between, lowest - 2)}");
        // (A foot with its toes up has body in those columns higher than the lowest row, so look down the whole band.)
        bool Body(int x) { for (int y = lowest - band; y <= lowest; y++) if (IsBody(walker, empty, x, y)) return true; return false; }
        Assert.True(Body((left.From + left.To) / 2));
        Assert.True(Body((right.From + right.To) / 2));
    }

    [GraphicsFact]
    public void The_standing_picture_through_the_skinned_path_is_step_1s_within_the_dither()
    {
        byte[] old = Draw(walk: false, skinned: false, withBody: true, out string error);
        Assert.True(old.Length > 0, error);
        byte[] now = Draw(walk: false, skinned: true, withBody: true, out error);
        Assert.True(now.Length > 0, error);
        GraphicsForTests.Keep("stage7-standing-step-1", old, W, H);
        GraphicsForTests.Keep("stage7-standing-skinned", now, W, H);

        long sum = 0;
        int moved = 0;
        for (int i = 0; i < old.Length; i += 4)
        {
            int most = 0;
            for (int c = 0; c < 3; c++)
            {
                int d = Math.Abs(old[i + c] - now[i + c]);
                sum += d;
                most = Math.Max(most, d);
            }
            if (most > 4) moved++;
        }
        double mean = (double)sum / (old.Length / 4 * 3);
        // The capture test's own bar for two frames of one still view: under a level a channel, and under a pixel in a
        // thousand moving by more than four levels.
        Assert.InRange(mean, 0.0, 1.0);
        Assert.InRange(moved, 0, W * H / 1000);
    }

    // A person drawn after the updates named: each true is a frame with the body hidden, standing in the stride that is
    // not the last one's; the last frame shows it walking at a quarter of its stride. The census sees the last frame's meshes.
    private static byte[] DrawAfter(bool[] hiddenFrames, bool lastHidden, out MeshCensus.KindCount people, out string error)
    {
        var person = Population.Of(7);
        var (_, human) = Human.Fit(person);
        var (shape, normals, boneIndices, boneWeights) = Human.DrawnSkinned(human.Standing());
        var ready = WorldPicture.Ready.OfSkinned(shape, normals, Human.Materials, boneIndices, boneWeights,
                                                 Human.BoneCount, Human.BoneParts.ToArray());
        WorldPicture.Walk Stride(float phase)
            => new(HumanWalk.Parts(BodyPose.Walking(phase, Gait.StepLength(1.4f), HumanWalk.LawHeight(human.PartJoints())), human.PartJoints()));
        var picture = new WorldPicture { Runner = work => work() };
        var census = new MeshCensus();
        Vector3 eye = new(3.2f, 0.9f, 0f), target = new(0f, 0.82f, 0f);
        MeshCensus.KindCount found = default;
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            scene.Census = census;
            scene.CensusKind = "person";
            var light = ClientGraphicsSystem.LightAt(12f, 80);
            ClientGraphicsSystem.Apply(scene, light);
            scene.Sky(new Vector3(0.25f, 0.45f, 0.9f), 4000f);
            scene.ExposureEv100(15f);
            float phase = 0.7f;
            foreach (bool hidden in hiddenFrames)
            {
                var stale = new[] { new WorldPicture.Body(1, shape, Human.Materials, new Vector3(0f, 0f, 2f), Quaternion.Identity,
                                                         Ready: ready, Walk: Stride(phase), Hidden: hidden) };
                picture.Update(scene, Lawn(), stale, double.MaxValue);
                phase += 0.1f;
            }
            var last = new[] { new WorldPicture.Body(1, shape, Human.Materials, Vector3.Zero, Quaternion.Identity,
                                                    Ready: ready, Walk: Stride(0.25f), Hidden: lastHidden) };
            picture.Update(scene, Lawn(), last, double.MaxValue);
            scene.Camera(eye, target);
            census.Count(eye, Vector3.UnitX).Kinds.TryGetValue("person", out found);
        }, out error);
        people = found;
        return rgba ?? Array.Empty<byte>();
    }

    [GraphicsFact]
    public void A_hidden_person_is_parked_and_comes_back_at_the_pose_of_the_frame_that_shows_them()
    {
        byte[] direct = DrawAfter(Array.Empty<bool>(), false, out var shown, out string error);
        Assert.True(direct.Length > 0, error);
        byte[] returned = DrawAfter(new[] { false, true, true }, false, out var back, out error);
        Assert.True(returned.Length > 0, error);
        byte[] hidden = DrawAfter(new[] { false, true }, true, out var parked, out error);
        Assert.True(hidden.Length > 0, error);
        byte[] ground = Draw(walk: true, skinned: true, withBody: false, out error);
        Assert.True(ground.Length > 0, error);
        GraphicsForTests.Keep("stage9-person-hidden", hidden, W, H);
        GraphicsForTests.Keep("stage9-person-returned", returned, W, H);

        Assert.True(shown.Meshes > 0);
        Assert.Equal(0, shown.Parked);
        Assert.Equal(0, back.Parked);
        Assert.Equal(shown.Meshes, parked.Parked);
        Assert.Equal(0, parked.Casting);

        // Hidden is the ground alone; shown again it is the picture of a person who was never hidden, in the new pose.
        Assert.Equal(ground, hidden);
        Assert.Equal(direct, returned);
        Assert.NotEqual(ground, returned);
    }
}
