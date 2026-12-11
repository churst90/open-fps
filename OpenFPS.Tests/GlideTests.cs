using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>The picture between the game loop's frames: bodies slide, teleports jump, and the camera eases round.</summary>
public class GlideTests
{
    private static readonly MeshAsset Box = Figures.Box(Vector3.One);

    private static WorldPicture.Body[] At(params (int Id, Vector3 At)[] bodies)
        => bodies.Select(b => new WorldPicture.Body(b.Id, Box, new[] { "Generic" }, b.At, Quaternion.Identity)).ToArray();

    private static Vector3 Shown(Glide glide, WorldPicture.Body body, double now) => glide.Shown(body, glide.Progress(now)).Position;

    [Fact]
    public void A_body_slides_from_where_it_was_shown_to_where_the_new_frame_has_it()
    {
        var glide = new Glide();
        glide.Arrive(new object(), At((1, Vector3.Zero)), null, 0.0);
        var next = At((1, new Vector3(1f, 0f, 0f)));
        glide.Arrive(new object(), next, null, 0.1);
        // The gap so far is a quarter of the way from the first guess, 1/30 s, to the 0.1 s seen: 0.05 s.
        Assert.Equal(0.05, glide.Gap, 6);
        Assert.Equal(0f, Shown(glide, next[0], 0.1).X, 5);
        Assert.Equal(0.5f, Shown(glide, next[0], 0.125).X, 5);
        Assert.Equal(1f, Shown(glide, next[0], 0.15).X, 5);
        Assert.Equal(1f, Shown(glide, next[0], 0.5).X, 5);
    }

    [Fact]
    public void A_frame_that_comes_mid_slide_starts_from_where_the_body_is_shown()
    {
        var glide = new Glide();
        glide.Arrive(new object(), At((1, Vector3.Zero)), null, 0.0);
        glide.Arrive(new object(), At((1, new Vector3(1f, 0f, 0f))), null, 0.1);
        float before = Shown(glide, At((1, Vector3.Zero))[0], 0.125).X;
        var third = At((1, new Vector3(2f, 0f, 0f)));
        glide.Arrive(new object(), third, null, 0.125);
        Assert.Equal(before, Shown(glide, third[0], 0.125).X, 5);
        // The same frame again changes nothing.
        glide.Arrive(third, third, null, 0.13);
        glide.Arrive(third, third, null, 0.2);
        Assert.Equal(2f, Shown(glide, third[0], 0.5).X, 5);
    }

    [Fact]
    public void A_body_moved_faster_than_anything_moves_is_shown_there_at_once_and_a_new_one_where_it_is()
    {
        var glide = new Glide();
        glide.Arrive(new object(), At((1, Vector3.Zero)), null, 0.0);
        // 100 m in a tenth of a second is 1,000 m/s: a teleport. Body 2 is new.
        var next = At((1, new Vector3(100f, 0f, 0f)), (2, new Vector3(5f, 0f, 5f)));
        glide.Arrive(new object(), next, null, 0.1);
        Assert.Equal(100f, Shown(glide, next[0], 0.1).X, 5);
        Assert.Equal(new Vector3(5f, 0f, 5f), Shown(glide, next[1], 0.1));
        // 10 m in the same time is a fast car's 100 m/s, and slides.
        var car = At((1, new Vector3(110f, 0f, 0f)));
        glide.Arrive(new object(), car, null, 0.2);
        Assert.Equal(100f, Shown(glide, car[0], 0.2).X, 5);
    }

    [Fact]
    public void A_light_on_a_car_goes_where_the_car_is_shown()
    {
        var glide = new Glide();
        glide.Arrive(new object(), At((7, Vector3.Zero)), null, 0.0);
        glide.Arrive(new object(), At((7, new Vector3(0f, 0f, 2f))), null, 0.1);
        // A headlamp 2 m ahead of the car's middle, beam along +z, is 2 m ahead of where the car is shown.
        var (at, axis) = glide.Carried(7, new Vector3(0f, 0.7f, 4f), Vector3.UnitZ, glide.Progress(0.125));
        Assert.Equal(new Vector3(0f, 0.7f, 3f), at);
        Assert.Equal(Vector3.UnitZ, axis);
        // A light on no body seen stays where it is.
        Assert.Equal((Vector3.One, Vector3.UnitX), glide.Carried(99, Vector3.One, Vector3.UnitX, 0.5f));
    }

    [Fact]
    public void A_turn_slides_round_instead_of_jumping()
    {
        var glide = new Glide();
        var north = Vector3.UnitZ;
        var (_, first) = glide.Look(Vector3.Zero, north, 0.0);
        Assert.Equal(north, first);
        // A 45-degree tap to the left: one 60 Hz drawing later the view is part of the way round.
        var left = Vector3.Normalize(new Vector3(1f, 0f, 1f));
        float Degrees(Vector3 a, Vector3 b) => MathF.Acos(Math.Clamp(Vector3.Dot(a, b), -1f, 1f)) * 180f / MathF.PI;
        double t = 0.0;
        var (_, f) = glide.Look(Vector3.Zero, left, t += 1.0 / 60.0);
        Assert.InRange(Degrees(f, north), 5f, 20f);
        Assert.True(f.X > 0f, "it turns the way pressed");
        while (t < 0.23) (_, f) = glide.Look(Vector3.Zero, left, t += 1.0 / 60.0);
        Assert.InRange(Degrees(f, left), 0f, 1f);
        // A half turn goes round the vertical, not over the head.
        var (_, half) = glide.Look(Vector3.Zero, -left, t += 1.0 / 60.0);
        Assert.Equal(0f, half.Y, 4);
        // Before any frame the eye is where it is; after one, it slides as the bodies do.
        Assert.Equal(new Vector3(3f, 1.7f, 0f), glide.Look(new Vector3(3f, 1.7f, 0f), left, t).Eye);
    }

    [Fact]
    public void The_eye_slides_with_the_bodies_and_a_reset_forgets_everything()
    {
        var glide = new Glide();
        glide.Arrive(new object(), At(), new Vector3(0f, 1.7f, 0f), 0.0);
        glide.Arrive(new object(), At(), new Vector3(0f, 1.7f, 1f), 0.1);
        Assert.Equal(0.5f, glide.Look(Vector3.Zero, Vector3.UnitZ, 0.125).Eye.Z, 5);
        glide.Reset();
        Assert.Equal(1f, glide.Progress(0.125));
        Assert.Equal(new Vector3(9f, 1.7f, 9f), glide.Look(new Vector3(9f, 1.7f, 9f), Vector3.UnitZ, 0.2).Eye);
    }
}
