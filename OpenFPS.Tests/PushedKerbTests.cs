using System.Numerics;
using OpenFPS.Physics;
using OpenFPS.Sound.Core;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A pushed thing's wheel meets a step at its edge (docs/CONTACT_IN_TIME.md section 18): the push needed to climb it is
/// W sqrt(2 r h - h^2) / (r - h), so a 125 mm castor climbs a sill and stops at a kerb, and a 250 mm wheel climbs more.
/// </summary>
public class PushedKerbTests
{
    private const float KerbAt = 2.5f;
    private const float Reaction = 0.15f;
    private readonly ITestOutputHelper _o;
    public PushedKerbTests(ITestOutputHelper o) => _o = o;

    /// <summary>Walks the thing at the walk into a step <paramref name="height"/> high, <see cref="KerbAt"/> ahead, for
    /// <paramref name="seconds"/>. A person who feels it stop does not lean on it for ever: with
    /// <paramref name="easeOff"/> they stop pushing once it has been still for a third of a second. Returns how far its
    /// middle got, the most its wheels' floor rose and where that floor ended.</summary>
    private (float Reached, float Rise, float Final) Walk(PushedBuild build, float height, float seconds, bool easeOff = true, bool coast = false)
    {
        using var w = new BodyWorld();
        w.Add(w.AddBox(new Vector3(50f, 0.5f, 50f)), BodyMotion.Static, new Vector3(0f, -0.5f, 0f), Quaternion.Identity, "Concrete");
        if (height > 0f)
            w.Add(w.AddBox(new Vector3(20f, height / 2f, 50f)), BodyMotion.Static, new Vector3((coast ? 0.9f : KerbAt) + 20f, height / 2f, 0f),
                  Quaternion.Identity, "Concrete");
        var thing = new PushedThing(w, build.Body, Vector3.Zero, 0f);
        var pusher = new Pusher(thing) { Forward = 1f };
        if (coast) w.SetVelocity(thing.Body, Vector3.UnitX * Pusher.WalkPace);
        float rise = 0f, still = 0f, pitch = 0f;
        bool slack = false;
        for (int i = 0; i < (int)(seconds / BodyWorld.StepSeconds); i++)
        {
            var hands = pusher.Next();
            // Slack hands rest where the handle is and move as it does: no force.
            if (slack) hands = new Hold(thing.Handle, w.PointVelocity(thing.Body, thing.Handle), Vector3.UnitX);
            thing.Push(coast ? null : hands);
            w.Step();
            rise = MathF.Max(rise, thing.Foot.Y);
            still = w.Velocity(thing.Body).Length() < 0.3f && i * BodyWorld.StepSeconds > 1.5f ? still + BodyWorld.StepSeconds : 0f;
            if (easeOff && still > Reaction) slack = true;
            pitch = MathF.Max(pitch, MathF.Acos(Math.Clamp(Vector3.Transform(Vector3.UnitY, w.Orientation(thing.Body)).Y, -1f, 1f)));
        }
        _o.WriteLine($"most tilt {pitch * 180f / MathF.PI:F1} degrees");
        return (thing.Foot.X, rise, thing.Foot.Y);
    }

    /// <summary>A low box of 20 kg on four <paramref name="radius"/> castors that do not swivel, so a push along the floor
    /// is all there is to it: its handle at the back, as low as the box lets it be.</summary>
    private static PushedFrame Low(float radius)
    {
        var wheel = PushedBuild.ShoppingCart.Body.Wheels[0] with { Radius = radius, Swivels = false, Trail = 0f };
        return new PushedFrame("low", 20f, 0.5f, 0.5f, 2f * radius + 0.12f,
            new[] { wheel with { Along = 0.2f, Left = 0.2f }, wheel with { Along = 0.2f, Left = -0.2f },
                    wheel with { Along = -0.2f, Left = 0.2f }, wheel with { Along = -0.2f, Left = -0.2f } },
            -0.25f, "Metal");
    }

    /// <summary>Pushes the low box through its axles' height by a push that rises slowly from nothing, into a step
    /// <paramref name="height"/> high, 1 m ahead. Returns the push when its front wheels first carry nothing: the edge carries their load.</summary>
    private float Climbing(float radius, float height)
    {
        using var w = new BodyWorld();
        w.Add(w.AddBox(new Vector3(50f, 0.5f, 50f)), BodyMotion.Static, new Vector3(0f, -0.5f, 0f), Quaternion.Identity, "Concrete");
        w.Add(w.AddBox(new Vector3(20f, height / 2f, 50f)), BodyMotion.Static, new Vector3(0.2f + MathF.Sqrt(2f * radius * height - height * height) + 0.01f + 20f, height / 2f, 0f), Quaternion.Identity, "Concrete");
        var thing = new PushedThing(w, Low(radius), Vector3.Zero, 0f);
        for (int i = 0; i < 240; i++) { thing.Push(null); w.Step(); }
        float push = 0f;
        for (int i = 0; i < (int)(20f / BodyWorld.StepSeconds); i++)
        {
            // A push through the axles' height, so that it moves no load from the back wheels to the front, which rises
            // slowly, a few newtons a second.
            push += 20f * BodyWorld.StepSeconds;
            thing.Push(null);
            w.AddForce(thing.Body, Vector3.UnitX * push, thing.PointOf(0f, 0f, -radius));
            w.Step();
            if (thing.Wheels[0].Load < 1f && thing.Wheels[1].Load < 1f) return push;
        }
        return float.PositiveInfinity;
    }

    [Theory]
    [InlineData(0.0625f, 0.01f)]
    [InlineData(0.0625f, 0.02f)]
    [InlineData(0.0625f, 0.03f)]
    [InlineData(0.125f, 0.03f)]
    [InlineData(0.125f, 0.06f)]
    public void A_wheel_climbs_a_step_when_the_push_nears_the_statics_of_its_edge(float r, float h)
    {
        float meets = MathF.Sqrt(2f * r * h - h * h) / (r - h);
        float weight = 20f * 9.81f;
        // The front pair carries half the weight, and the back pair rolls on with its resistance. The wheel climbs a
        // little under the static push, as a push that rises through time carries some speed over the edge.
        float expected = weight / 2f * meets + 0.06f * weight / 2f;
        float push = Climbing(r, h);
        _o.WriteLine($"r {r * 1000f:F0} mm, h {h * 1000f:F0} mm: climbs at {push:F0} N, the statics of the front pair {expected:F0} N");
        Assert.InRange(push, 0.3f * expected, 1.1f * expected);
    }

    [Fact]
    public void A_larger_wheel_needs_less_push_for_the_same_step_and_a_higher_step_needs_more()
    {
        Assert.True(Climbing(0.125f, 0.03f) < Climbing(0.0625f, 0.03f));
        Assert.True(Climbing(0.0625f, 0.01f) < Climbing(0.0625f, 0.02f));
        Assert.True(Climbing(0.0625f, 0.02f) < Climbing(0.0625f, 0.03f));
    }

    [Fact]
    public void A_wheel_cannot_climb_a_step_as_high_as_its_radius()
    {
        Assert.True(float.IsPositiveInfinity(Climbing(0.0625f, 0.07f)), "a 125 mm castor climbed a 70 mm step");
    }

    [Fact]
    public void A_cart_walked_into_a_kerb_stops_at_it_and_ends_on_the_floor()
    {
        var (reached, _, final) = Walk(PushedBuild.ShoppingCart, 0.15f, 8f);
        Assert.True(reached < KerbAt, $"the cart's middle got to {reached:F2} m, past the kerb at {KerbAt} m");
        Assert.InRange(final, -0.01f, 0.01f);
    }

    [Fact]
    public void A_cart_walked_over_a_sill_goes_on_and_ends_on_top_of_it()
    {
        var (reached, _, final) = Walk(PushedBuild.ShoppingCart, 0.02f, 8f);
        Assert.True(reached > KerbAt + 1f, $"the cart stopped at {reached:F2} m");
        Assert.InRange(final, 0.015f, 0.025f);
    }

    [Fact]
    public void A_hand_truck_climbs_what_a_cart_cannot()
    {
        var (truck, _, onTop) = Walk(PushedBuild.HandTruck, 0.04f, 8f);
        Assert.True(truck > KerbAt + 1f, $"the hand truck stopped at {truck:F2} m");
        Assert.InRange(onTop, 0.02f, 0.05f);
        var (_, _, cart) = Walk(PushedBuild.ShoppingCart, 0.04f, 8f);
        Assert.False(cart is > 0.02f and < 0.05f, "the cart climbed a 4 cm step as the truck did");
    }

    [Fact]
    public void A_cart_coasting_into_a_kerb_is_thrown_back_and_rests_on_the_floor()
    {
        var (reached, _, final) = Walk(PushedBuild.ShoppingCart, 0.15f, 8f, coast: true);
        Assert.True(reached < 1.2f);
        Assert.InRange(final, -0.01f, 0.01f);
    }
}
