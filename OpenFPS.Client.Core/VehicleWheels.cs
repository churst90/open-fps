using System.Numerics;
using OpenFPS.Sound;

namespace OpenFPS.Client.Core;

/// <summary>
/// The wheels the picture draws from a vehicle's chassis (docs/GRAPHICS.md 7.4, steps 1 to 3): where each sits in
/// its body's frame, and the client's laws on the server's wheel states. Nothing here is per vehicle or per map:
/// the axles, tracks and tyres are the physics' own (<see cref="OpenFPS.Physics.ChassisSpec"/>), and the order is
/// the wire's, front axle first and left before right.
/// </summary>
public static class VehicleWheels
{
    /// <summary>One wheel's place in its body's frame (x right, y up from the road, z forward), and its tyre's
    /// size, metres.</summary>
    /// <param name="X">Half the axle's track to the right of the centre line (or zero, one wheel on it).</param>
    /// <param name="Y">The tyre's unloaded radius: the hub stands that far over the road at no travel.</param>
    /// <param name="Z">The axle's place along the body.</param>
    /// <param name="Radius">The tyre's unloaded radius, m.</param>
    /// <param name="Width">The tyre's section width, m.</param>
    /// <param name="RimRadius">The rim's radius, m: half the rim's diameter from the size code.</param>
    /// <param name="Steered">Whether the axle steers, so the wire's swivel turns it.</param>
    public readonly record struct Fit(float X, float Y, float Z, float Radius, float Width, float RimRadius, bool Steered);

    /// <summary>Each wheel a vehicle's chassis has, in its order: front axle first, left before right.</summary>
    public static Fit[] Of(VehicleProfile vehicle)
    {
        var chassis = vehicle.Mechanics.Running;
        var fits = new List<Fit>();
        foreach (var axle in chassis.Axles)
        {
            float half = 0.5f * axle.TrackMetres;
            var tyre = axle.Tyre;
            for (int side = 0; side < axle.Wheels; side++)
            {
                float x = axle.Wheels == 1 ? 0f : side == 0 ? -half : half;
                fits.Add(new Fit(x, tyre.UnloadedRadiusMetres, axle.Z, tyre.UnloadedRadiusMetres,
                                 tyre.WidthMm / 1000f, tyre.RimInches * 0.0254f * 0.5f, axle.Steered));
            }
        }
        return fits.ToArray();
    }

    /// <summary>
    /// A wheel's angle <paramref name="seconds"/> later at <paramref name="radiansPerSecond"/>, radians: the
    /// spin the wire's angular speed carries it through between states.
    /// </summary>
    public static float Spin(float radians, float radiansPerSecond, float seconds)
        => radians + radiansPerSecond * seconds;

    /// <summary>
    /// The body's lean from its wheels' spring travel (closing positive, m): how far it lifts (the mean travel),
    /// its nose-down pitch from the front's less the rear's travel over the wheelbase, and its left-down roll
    /// from the left's less the right's over the track. What a host uses when the vehicle's transform does not
    /// already carry the springs' attitude.
    /// </summary>
    public static (float Lift, float Pitch, float Roll) Lean(ReadOnlySpan<Fit> wheels, ReadOnlySpan<float> travel)
    {
        if (wheels.Length == 0 || travel.Length != wheels.Length) return (0f, 0f, 0f);
        float front = 0f, rear = 0f, frontZ = 0f, rearZ = 0f, left = 0f, right = 0f, track = 0f;
        int fronts = 0, rears = 0, lefts = 0, rights = 0;
        float lo = float.MaxValue, hi = float.MinValue;
        foreach (var w in wheels) { lo = MathF.Min(lo, w.Z); hi = MathF.Max(hi, w.Z); }
        float mid = 0.5f * (lo + hi);
        float lift = 0f;
        for (int i = 0; i < wheels.Length; i++)
        {
            var w = wheels[i];
            float at = travel[i];
            lift += at;
            if (w.Z > mid) { front += at; frontZ += w.Z; fronts++; }
            else { rear += at; rearZ += w.Z; rears++; }
            if (w.X < 0f) { left += at; lefts++; }
            else if (w.X > 0f) { right += at; rights++; }
        }
        lift /= wheels.Length;
        float wheelbase = fronts > 0 && rears > 0 ? frontZ / fronts - rearZ / rears : 0f;
        float pitch = wheelbase > 1e-4f ? MathF.Atan((front / fronts - rear / rears) / wheelbase) : 0f;
        if (lefts > 0 && rights > 0)
        {
            // The track is the mean distance between a left and a right wheel, twice the mean half-track.
            float half = 0f;
            int pairs = 0;
            foreach (var w in wheels)
                if (w.X > 0f) { half += w.X; pairs++; }
            track = pairs > 0 ? 2f * half / pairs : 0f;
        }
        float roll = track > 1e-4f ? MathF.Atan((left / lefts - right / rights) / track) : 0f;
        return (lift, pitch, roll);
    }
}
