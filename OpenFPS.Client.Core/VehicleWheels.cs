using System.Numerics;
using OpenFPS.Graphics;
using OpenFPS.Sound;

namespace OpenFPS.Client.Core;

/// <summary>
/// The wheels the picture draws from a vehicle's chassis (docs/GRAPHICS.md 7.4, steps 1 to 3): where each sits in
/// its body's frame. Nothing here is per vehicle or per map:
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
    public readonly record struct Fit(float X, float Y, float Z, float Radius, float Width, float RimRadius, bool Steered,
                                      int Tyres = 1);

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
                                 tyre.WidthMm / 1000f, tyre.RimInches * 0.0254f * 0.5f, axle.Steered,
                                 Math.Max(1, axle.TyresPerWheel)));
            }
        }
        return fits.ToArray();
    }

    /// <summary>Where a measured body is fitted on <paramref name="vehicle"/> (<see cref="MeasuredBody"/>): its length,
    /// width and height, and its first and last axles from its <paramref name="wheels"/>; null for a vehicle of one
    /// axle.</summary>
    public static MeasuredBody.Fit? BodyFitOf(VehicleProfile vehicle, IReadOnlyList<Fit> wheels)
    {
        if (wheels.Count < 2 || wheels.Max(f => f.Z) <= wheels.Min(f => f.Z)) return null;
        var placed = vehicle.Mechanics.Running.Axles;
        var axles = wheels.Select(w => w.Z).Distinct().Order()
            .Select(z =>
            {
                var on = wheels.Where(w => w.Z == z).ToList();
                var spec = placed.FirstOrDefault(a => MathF.Abs(a.Z - z) < 1e-4f);
                float track = spec?.TrackMetres ?? 2f * on.Max(w => MathF.Abs(w.X));
                return new MeasuredBody.Axle(z, on[0].Y, track, on[0].Width);
            }).ToArray();
        return new MeasuredBody.Fit(vehicle.LengthMetres, vehicle.WidthMetres, axles[^1], axles[0],
                                    vehicle.HeightMetres, axles);
    }
}
