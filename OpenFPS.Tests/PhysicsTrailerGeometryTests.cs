using OpenFPS.Physics;

namespace OpenFPS.Tests;

/// <summary>
/// The 48 ft dry van's geometry (docs/TRAILER.md stage 1): the body, kingpin, tandem and tyre figures
/// agree with each other, and with the tractor kingpin lead and the steady minimum radius.
/// </summary>
public class PhysicsTrailerGeometryTests
{
    private static void Near(float expected, float actual, float tolerance = 1e-4f)
        => Assert.True(MathF.Abs(expected - actual) <= tolerance, $"{actual:F6} is not {expected:F6} within {tolerance}");

    [Fact]
    public void TheTrailerFiguresAgreeWithEachOther()
    {
        Near(14.6304f, TrailerGeometry.BodyLengthMetres);
        Near(2.5908f, TrailerGeometry.BodyWidthMetres);
        Near(4.1148f, TrailerGeometry.BodyHeightMetres);
        Near(TrailerGeometry.BodyLengthMetres / 2f, TrailerGeometry.NoseZ);
        Near(-TrailerGeometry.BodyLengthMetres / 2f, TrailerGeometry.RearZ);
        Near(TrailerGeometry.NoseZ - TrailerGeometry.KingpinSetbackMetres, TrailerGeometry.KingpinZ);
        Near(TrailerGeometry.KingpinZ, TrailerGeometry.BodyCentreBehindKingpinMetres);
        Near(TrailerGeometry.KingpinZ - TrailerGeometry.TandemCentreZ, TrailerGeometry.KingpinToTandemMetres);
        Near(TrailerGeometry.KingpinToTandemMetres - 5.081016f, TrailerGeometry.BodyCentreBehindKingpinMetres);
        Near(TrailerGeometry.TandemCentreZ + TrailerGeometry.TandemSpreadMetres / 2f, TrailerGeometry.TandemAxleForwardZ);
        Near(TrailerGeometry.TandemCentreZ - TrailerGeometry.TandemSpreadMetres / 2f, TrailerGeometry.TandemAxleRearZ);
        Near(TrailerGeometry.TandemCentreZ - TrailerGeometry.RearZ, TrailerGeometry.RearOverhangMetres);
        Near(TrailerGeometry.KingpinZ - TrailerGeometry.LandingGearBehindKingpinMetres, TrailerGeometry.LandingGearZ);
        Near(TrailerGeometry.TandemSpreadMetres, TrailerGeometry.TandemAxleForwardZ - TrailerGeometry.TandemAxleRearZ);
        Near(TrailerGeometry.TractorKingpinZ - TrailerGeometry.TractorTandemCentreZ, TrailerGeometry.TractorKingpinLeadMetres);
        Near(0.373f, TrailerGeometry.TractorKingpinLeadMetres);
        Near(0.507f, TrailerGeometry.TyreUnloadedRadiusMetres);
        Near(TyreSize.Parse("295/75R22.5").UnloadedRadiusMetres, TrailerGeometry.TyreUnloadedRadiusMetres);
        Assert.Equal(TyreSize.Parse("295/75R22.5"), TrailerGeometry.Tyre);
        float minimum = MathF.Sqrt(TrailerGeometry.KingpinToTandemMetres * TrailerGeometry.KingpinToTandemMetres
                                   - TrailerGeometry.TractorKingpinLeadMetres * TrailerGeometry.TractorKingpinLeadMetres);
        Near(minimum, TrailerGeometry.MinTandemRadiusMetres, 1e-3f);
        Assert.InRange(TrailerGeometry.MinTandemRadiusMetres, 11.4757f, 11.4759f);
        Near(6030f, TrailerGeometry.EmptyMassKg, 1e-2f);
        Assert.Equal(8, TrailerGeometry.TyreCount);
        Assert.Equal(4, TrailerGeometry.WheelPositions);
        Near(MathF.PI * 0.5f, TrailerGeometry.MaxArticulationRad);
    }
}
