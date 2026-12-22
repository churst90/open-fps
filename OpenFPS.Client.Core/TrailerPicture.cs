using OpenFPS.Graphics;
using OpenFPS.Physics;

namespace OpenFPS.Client.Core;

/// <summary>
/// The trailer's picture figures, read once from <see cref="TrailerGeometry"/> (docs/TRAILER.md section 1):
/// the body, landing gear and tandem never type a length, width, height or axle position again.
/// </summary>
public static class TrailerPicture
{
    public static TrailerBody.Figures Figures { get; } = new(
        TrailerGeometry.BodyLengthMetres, TrailerGeometry.BodyWidthMetres, TrailerGeometry.BodyHeightMetres,
        TrailerGeometry.DeckHeightMetres, TrailerGeometry.UndersideMetres,
        TrailerGeometry.NoseZ, TrailerGeometry.RearZ, TrailerGeometry.KingpinZ, TrailerGeometry.LandingGearZ,
        TrailerGeometry.TandemAxleForwardZ, TrailerGeometry.TandemAxleRearZ, TrailerGeometry.TandemCentreZ,
        TrailerGeometry.WheelTrackMetres, TrailerGeometry.TyreUnloadedRadiusMetres,
        TrailerGeometry.Tyre.WidthMm / 1000f, TrailerGeometry.Tyre.RimInches * 0.0254f * 0.5f,
        TrailerGeometry.FifthWheelHeightMetres);
}
