using OpenFPS.Graphics;
using OpenFPS.Sound;

namespace OpenFPS.Client.Core;

/// <summary>
/// The trailer's wheels in its body's frame (docs/TRAILER.md sections 1 and 5): two dual axles where
/// TrailerFollower puts them, duals and Budd wheels as the tractor's drive tandem has them. The order is the
/// wire's, forward axle first and left before right.
/// </summary>
public static class TrailerWheels
{
    private const string Preset = "dry_van_48";
    private static readonly VehicleWheels.Fit[] Fits = Of(TrailerProfile.ByName(Preset));

    /// <summary>Each wheel position of the 48 ft dry van, in the wire's order.</summary>
    public static VehicleWheels.Fit[] Of() => Fits;

    /// <summary>Each wheel position of <paramref name="trailer"/>, in the wire's order.</summary>
    public static VehicleWheels.Fit[] Of(TrailerProfile trailer)
    {
        var fits = new List<VehicleWheels.Fit>();
        foreach (var axle in trailer.Axles)
        {
            float half = 0.5f * axle.TrackMetres;
            var tyre = axle.Tyre;
            for (int side = 0; side < axle.Wheels; side++)
            {
                float x = axle.Wheels == 1 ? 0f : side == 0 ? -half : half;
                fits.Add(new VehicleWheels.Fit(x, tyre.UnloadedRadiusMetres, axle.Z, tyre.UnloadedRadiusMetres,
                                               tyre.WidthMm / 1000f, tyre.RimInches * 0.0254f * 0.5f, axle.Steered,
                                               Math.Max(1, axle.TyresPerWheel)));
            }
        }
        return fits.ToArray();
    }
}
