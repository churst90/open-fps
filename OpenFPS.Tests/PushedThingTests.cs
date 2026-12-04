using System.Numerics;
using OpenFPS.Physics;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// A pushed thing as a body (docs/CONTACT_IN_TIME.md section 15): it stands on its wheels, goes straight when pushed
/// straight, turns about its fixed axle, rolls down a ramp to a wall and stops there, and let go rolls on and stops by
/// its rolling resistance.
/// </summary>
public class PushedThingTests
{
    private const float Walk = 1.2f;

    private static int Floor(BodyWorld w, Quaternion tilt)
        => w.Add(w.AddBox(new Vector3(50f, 0.5f, 50f)), BodyMotion.Static, Vector3.Transform(new Vector3(0f, -0.5f, 0f), tilt), tilt, "Concrete");

    private static float Yaw(BodyWorld w, int body)
    {
        var forward = Vector3.Transform(Vector3.UnitX, w.Orientation(body));
        return MathF.Atan2(-forward.Z, forward.X);
    }

    private static float Speed(BodyWorld w, int body) => w.Velocity(body).Length();

    private static void Step(BodyWorld w, PushedThing thing, Hold? hand)
    {
        thing.Push(hand);
        w.Step();
    }

    /// <summary>A person setting off from standing to <paramref name="pace"/> along <paramref name="way"/>, the hands
    /// on the handle from <paramref name="from"/>: the pace rises over <paramref name="seconds"/> as a minimum-jerk
    /// profile (Flash and Hogan, J. Neurosci. 5 (1985) 1688), the smooth way a hand moves, and holds after. The
    /// person turns at <see cref="Turning"/> radians a second to the left and faces the way they turn; they twist the
    /// handle to steer and walk where it goes, so across their facing the hands stay where the handle is and move
    /// as it does.</summary>
    private sealed class Walker(Vector3 from, Vector3 way, float pace, float seconds = 1f)
    {
        private float _t;
        private Vector3 _at = from, _way = way, _handle = from;

        public float Turning { get; set; }

        public Hold Next(Vector3 handle)
        {
            float tau = Math.Clamp(_t / seconds, 0f, 1f);
            float speed = pace * tau * tau * tau * (10f + tau * (-15f + 6f * tau));
            _way = Vector3.Transform(_way, Quaternion.CreateFromAxisAngle(Vector3.UnitY, Turning * BodyWorld.StepSeconds));
            var ahead = _at - handle;
            ahead.Y = 0f;
            _at = handle + _way * Vector3.Dot(ahead, _way) + Vector3.UnitY * (_at.Y - handle.Y);
            _at += _way * (speed * BodyWorld.StepSeconds);
            var across = (handle - _handle) / BodyWorld.StepSeconds;
            across -= _way * Vector3.Dot(across, _way) + Vector3.UnitY * across.Y;
            _handle = handle;
            _t += BodyWorld.StepSeconds;
            return new Hold(_at, _way * speed + across, _way);
        }
    }

    [Fact]
    public void A_cart_let_alone_stands_on_its_wheels_and_they_carry_its_weight()
    {
        using var w = new BodyWorld();
        Floor(w, Quaternion.Identity);
        var cart = new PushedThing(w, PushedBuild.ShoppingCart.Body, Vector3.Zero, 0f);
        for (int i = 0; i < 240; i++) Step(w, cart, null);

        float carried = 0f;
        foreach (var wheel in cart.Wheels) { Assert.True(wheel.Grounded); carried += wheel.Load; }
        float weight = cart.Frame.MassKg * w.Gravity;
        Assert.InRange(carried, 0.98f * weight, 1.02f * weight);
        Assert.True(Speed(w, cart.Body) < 1e-3f, $"still moving at {Speed(w, cart.Body)} m/s");
        Assert.InRange(cart.PointOf(0f, 0f, 0f).Y, cart.Frame.MountHeight - 0.002f, cart.Frame.MountHeight + 0.002f);
    }

    [Fact]
    public void A_cart_pushed_straight_goes_straight()
    {
        using var w = new BodyWorld();
        Floor(w, Quaternion.Identity);
        var cart = new PushedThing(w, PushedBuild.ShoppingCart.Body, Vector3.Zero, 0f);
        var walker = new Walker(cart.Handle, Vector3.UnitX, Walk);
        int steps = (int)(6f / BodyWorld.StepSeconds);
        float lastSecond = 0f;
        for (int i = 0; i < steps; i++)
        {
            Step(w, cart, walker.Next(cart.Handle));
            if (i * BodyWorld.StepSeconds >= 5f) lastSecond += w.Velocity(cart.Body).X;
        }
        float mean = lastSecond / (1f / BodyWorld.StepSeconds);
        Assert.InRange(mean, 0.9f * Walk, 1.1f * Walk);
        Assert.True(MathF.Abs(w.Position(cart.Body).Z) < 0.01f, $"drifted {w.Position(cart.Body).Z} m sideways");
        Assert.True(MathF.Abs(Yaw(w, cart.Body)) < 0.5f * MathF.PI / 180f, $"turned {Yaw(w, cart.Body) * 180f / MathF.PI} degrees");
        foreach (var wheel in cart.Wheels) Assert.True(MathF.Abs(wheel.Swivel) < 1f * MathF.PI / 180f, $"a castor turned {wheel.Swivel} rad");
    }

    [Fact]
    public void A_cart_on_a_fixed_axle_turns_about_that_axle()
    {
        using var w = new BodyWorld();
        Floor(w, Quaternion.Identity);
        // The cart with its back pair on a fixed axle, as an American cart's are, walked at a walk through a turn of
        // 30 degrees to the left: the hands twist the handle and the cart follows, its fixed pair rolling round
        // without sliding sideways. Behind its axle the handle steers backwards, so a person who carried the hands
        // round their own curve would swing the nose the wrong way; they follow the handle instead.
        var body = PushedBuild.ShoppingCart.Body;
        body = body with { Wheels = body.Wheels.Select(x => x.Along < 0f ? x with { Swivels = false, Trail = 0f } : x).ToArray() };
        var cart = new PushedThing(w, body, Vector3.Zero, 0f);
        var walker = new Walker(cart.Handle, Vector3.UnitX, Walk);
        float worstSlip = 0f, leastLoad = float.MaxValue;
        for (int i = 0; i < (int)(4f / BodyWorld.StepSeconds); i++)
        {
            float t = i * BodyWorld.StepSeconds;
            walker.Turning = t >= 1.5f && t < 2.5f ? 30f * MathF.PI / 180f : 0f;
            Step(w, cart, walker.Next(cart.Handle));
            for (int j = 0; j < body.Wheels.Length; j++)
            {
                if (!body.Wheels[j].Swivels) worstSlip = MathF.Max(worstSlip, MathF.Abs(cart.Wheels[j].Slip));
                leastLoad = MathF.Min(leastLoad, cart.Wheels[j].Load);
            }
        }
        float turned = Yaw(w, cart.Body) * 180f / MathF.PI;
        Assert.InRange(turned, 27f, 33f);
        Assert.True(worstSlip < 0.02f, $"the fixed wheels slid sideways at {worstSlip} m/s");
        Assert.True(leastLoad > 0f, "a wheel left the floor");
    }

    [Fact]
    public void A_cart_let_go_on_a_ramp_rolls_down_to_the_wall_and_stops_there()
    {
        using var w = new BodyWorld();
        // Five degrees down toward +X: steeper than the castors' rolling resistance holds (tan 3.4 degrees).
        var tilt = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, -5f * MathF.PI / 180f);
        Floor(w, tilt);
        const float wallAt = 3f;
        w.Add(w.AddBox(new Vector3(0.1f, 1f, 2f)), BodyMotion.Static, Vector3.Transform(new Vector3(wallAt + 0.1f, 1f, 0f), tilt), tilt, "Concrete");
        var cart = new PushedThing(w, PushedBuild.ShoppingCart.Body, Vector3.Zero, 0f);
        var down = Vector3.Transform(Vector3.UnitX, tilt);
        float furthest = 0f;
        for (int i = 0; i < (int)(12f / BodyWorld.StepSeconds); i++)
        {
            Step(w, cart, null);
            furthest = MathF.Max(furthest, Vector3.Dot(cart.PointOf(cart.Frame.LengthMetres / 2f, 0f, 0f), down));
        }
        float nose = Vector3.Dot(cart.PointOf(cart.Frame.LengthMetres / 2f, 0f, 0f), down);
        Assert.True(furthest < wallAt + 0.02f, $"the nose went {furthest - wallAt} m into the wall");
        Assert.InRange(nose, wallAt - 0.05f, wallAt + 0.02f);
        Assert.True(Speed(w, cart.Body) < 0.02f, $"still moving at {Speed(w, cart.Body)} m/s");
    }

    [Fact]
    public void A_cart_let_go_at_a_walk_rolls_on_and_stops_by_its_rolling_resistance()
    {
        using var w = new BodyWorld();
        Floor(w, Quaternion.Identity);
        var cart = new PushedThing(w, PushedBuild.ShoppingCart.Body, Vector3.Zero, 0f);
        var walker = new Walker(cart.Handle, Vector3.UnitX, Walk);
        for (int i = 0; i < (int)(4f / BodyWorld.StepSeconds); i++) Step(w, cart, walker.Next(cart.Handle));
        float released = w.Velocity(cart.Body).X;
        float from = w.Position(cart.Body).X;
        int stoppedAt = -1;
        for (int i = 0; i < (int)(5f / BodyWorld.StepSeconds); i++)
        {
            Step(w, cart, null);
            if (stoppedAt < 0 && Speed(w, cart.Body) < 0.005f) stoppedAt = i;
        }
        Assert.True(stoppedAt > 0, "it never stopped");
        float rolled = w.Position(cart.Body).X - from;
        float expected = released * released / (2f * cart.Frame.Wheels[0].Rolling * w.Gravity);
        Assert.InRange(rolled, 0.85f * expected, 1.15f * expected);
        Assert.True(Speed(w, cart.Body) < 0.005f, $"crept on at {Speed(w, cart.Body)} m/s");
    }

    [Fact]
    public void A_hand_truck_held_still_stands_on_its_axle_and_the_hand()
    {
        using var w = new BodyWorld();
        Floor(w, Quaternion.Identity);
        var truck = new PushedThing(w, PushedBuild.HandTruck.Body, Vector3.Zero, 0f);
        Assert.True(truck.Frame.OneAxle);
        var at = truck.Handle;
        for (int i = 0; i < 360; i++) Step(w, truck, new Hold(at, Vector3.Zero));

        float carried = truck.HandForce.Y;
        foreach (var wheel in truck.Wheels) carried += wheel.Load;
        float weight = truck.Frame.MassKg * w.Gravity;
        Assert.InRange(carried, 0.97f * weight, 1.03f * weight);
        Assert.InRange(truck.HandForce.Y / weight, 0.2f, 0.8f);
        Assert.True(Speed(w, truck.Body) < 0.01f, $"still moving at {Speed(w, truck.Body)} m/s");
    }
}
