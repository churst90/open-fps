namespace OpenFPS.Physics;

/// <summary>
/// The 48 ft, 102 in, 13 ft 6 in dry van of docs/TRAILER.md section 1: its body, kingpin, tandem and
/// tyre figures, and the tractor kingpin point section 2 follows. The body frame has +Z forward, +X
/// right, +Y up and its origin on the road under the body's centre.
/// </summary>
public static class TrailerGeometry
{
    public const float BodyLengthMetres = 14.6304f;   // 48 ft, 1988 Lufkin TFV-1P ST and Trailmobile listings; 48 ft floor in 23 CFR 658.13(b)(1) (TRAILER.md 1).
    public const float BodyWidthMetres = 2.5908f;    // 102 in, 1988 Lufkin and Trailmobile listings; 102 in allowance in 23 CFR part 658 subpart B.
    public const float BodyHeightMetres = 4.1148f;   // 13 ft 6 in, 1988 Lufkin listing (TRAILER.md 1).
    public const float DeckHeightMetres = 1.27f;     // 50 in, current Roadlinx sheet; no 1988 listing gives it, to confirm (TRAILER.md 1).
    public const float UndersideMetres = 1.0668f;    // about 42 in, derived from the 50 in deck less frame depth, not measured, to confirm (TRAILER.md 1).
    public const float FifthWheelHeightMetres = 1.1938f; // 47 in, current Roadlinx and Hale sheets; common US tractor setting, to confirm (TRAILER.md 1).
    public const float NoseZ = 7.3152f;              // 48 ft nose half way ahead of the body centre, 7.3152 m (TRAILER.md 1).
    public const float RearZ = -7.3152f;             // 48 ft rear half way behind the body centre, -7.3152 m (TRAILER.md 1).
    public const float KingpinSetbackMetres = 0.9144f; // 36 in nose to kingpin centre, current Roadlinx, Utility and Hale sheets, to confirm (TRAILER.md 1).
    public const float KingpinZ = 6.4008f;           // nose 7.3152 less the 36 in setback 0.9144, body frame (TRAILER.md 1).
    public const float BodyCentreBehindKingpinMetres = KingpinZ; // C = K - 6.4008 f(phi), the kingpin ahead of the body centre (TRAILER.md 2).
    public const float KingpinToTandemMetres = 11.481816f; // 37.67 ft L, 1988 Pines 48-ft test trailer in the Phase B report, to confirm (TRAILER.md 1).
    public const float TandemCentreZ = -5.081016f;   // derived: 6.4008 - 11.481816 behind the body centre (TRAILER.md 1).
    public const float TandemSpreadMetres = 1.2446f; // 49 in, current Utility sheet; 48 in alternative, to confirm (TRAILER.md 1).
    public const float TandemAxleForwardZ = -4.458716f; // 5.081016 behind centre less half the 49 in spread (TRAILER.md 1).
    public const float TandemAxleRearZ = -5.703316f; // 5.081016 behind centre plus half the 49 in spread (TRAILER.md 1).
    public const float RearOverhangMetres = 2.234184f; // derived: 7.3152 - 5.081016 behind the tandem centre (TRAILER.md 1).
    public const float LandingGearBehindKingpinMetres = 2.5908f; // 102 in Hale baseline, current Roadlinx 105 in, to confirm (TRAILER.md 1).
    public const float LandingGearZ = 3.81f;         // body frame: kingpin 6.4008 less 102 in 2.5908 (TRAILER.md 1).
    public const float WheelTrackMetres = 1.816f;    // about 71.5 in, estimated inside a 102 in body, no period sheet found, to confirm (TRAILER.md 1).
    public const float EmptyMassKg = 6030f;          // 13,300 lb, typical 48-ft semitrailer in the Phase B report, a measured test estimate (TRAILER.md 1).
    public const string TyreCode = "295/75R22.5";    // same fitment as RunningGear.Cascadia6x4 (TRAILER.md 1-2).
    public static readonly TyreSize Tyre = TyreSize.Parse(TyreCode);
    public const float TyreUnloadedRadiusMetres = 0.507f; // 295/75R22.5: 22.5 in rim plus 75 % of 295 mm sidewall, same fitment as RunningGear.Cascadia6x4 (TRAILER.md 1-2).
    public const int TyreCount = 8;                  // 2 tandem axles, 4 dual wheel positions, 8 tyres (TRAILER.md 1).
    public const int WheelPositions = 4;             // two tandem axles, two wheel positions each, dual wheels (TRAILER.md 1).
    public const float TractorTandemCentreZ = -3.0f; // tractor drive tandem centre, between RunningGear.Cascadia6x4 axles at -2.352 and -3.648 (TRAILER.md 1).
    public const float TractorKingpinZ = -2.627f;    // fifth-wheel kingpin point in the tractor frame (TRAILER.md 1-2).
    public const float TractorKingpinLeadMetres = 0.373f; // kingpin ahead of the drive tandem centre: -2.627 - (-3.0), FHWA-RD-97-123 reference lead (TRAILER.md 1-2).
    public const float MaxArticulationRad = MathF.PI * 0.5f; // ±90 degrees from straight (TRAILER.md 2).
    public const float MinTandemRadiusMetres = 11.4757557f; // steady forward minimum sqrt(L^2 - a^2) = 11.4758 m (TRAILER.md 2).
}
