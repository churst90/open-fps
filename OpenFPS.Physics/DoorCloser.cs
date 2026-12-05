namespace OpenFPS.Physics;

/// <summary>
/// A door closer's law (docs/PHYSICS_BOUNDARY.md 18.18, 18.19), written once: the spring that shuts the leaf, the check valve
/// that lets it open easily, and the two oil valves that pace its shutting (sweep and latch). The sound models
/// (PushBarDoor and GlassDoor) and the leaf bodies of the game read these numbers here.
/// </summary>
public static class DoorCloser
{
    /// <summary>A closer's spring: torque at the latch, N m, rising per radian open, and the check valve's damping on opening, N m s.</summary>
    public readonly record struct Law(double TorqueNm, double RateNmPerRad, double OpeningNmS);

    /// <summary>A size 3-4 closer on a steel door: 35 N m at the latch, rising 6 N m per radian open, enough to drive a 3/4 in
    /// latch home against the up to 20 N it may take (A156.3) with friction on top. The check valve lets it open easily.</summary>
    public static readonly Law PushBar = new(35, 6, 2);

    /// <summary>The closer on an aluminium and glass leaf: a lighter spring that rises faster.</summary>
    public static readonly Law Glass = new(30, 8, 2);

    /// <summary>How far from the closer's arm to the leaf's face the shoe pushes, metres (where its force lands on the leaf).</summary>
    public const double ShoeMetres = 0.25;

    /// <summary>The last of a leaf's travel that runs on the latch valve, as a share of its swing: the same
    /// zone DoorSystem.LatchZone reads.</summary>
    public const double LatchZoneShare = 0.12;

    /// <summary>The spring's torque shutting the leaf at <paramref name="theta"/> radians open, N m.</summary>
    public static double SpringNm(in Law law, double theta) => law.TorqueNm + law.RateNmPerRad * Math.Max(0, theta);

    /// <summary>The latch valve's damping, N m s: it holds the shutting rate at <paramref name="latchSpeed"/> m/s of the free edge
    /// of a leaf <paramref name="width"/> metres wide, whatever the spring pushes with.</summary>
    public static double LatchValveNmS(in Law law, double theta, double width, double latchSpeed)
        => SpringNm(law, theta) / (latchSpeed / width);

    /// <summary>The sweep valve's damping, N m s: it paces the leaf over its swing in <paramref name="closeSeconds"/>
    /// (the whole swing, as a closer's sweep is set). The sound models render only the latch zone, so this is the
    /// game's own, as the doors' CloseSeconds are data.</summary>
    public static double SweepValveNmS(in Law law, double theta, double swingRadians, double closeSeconds)
        => SpringNm(law, theta) / (swingRadians / closeSeconds);

    /// <summary>The torque of the closer on a leaf at <paramref name="theta"/> open turning at <paramref name="rate"/> rad/s
    /// (positive opening), N m, positive opening: the spring shutting it, the check valve against opening, and the valve
    /// that paces it against shutting.</summary>
    public static double TorqueNm(in Law law, double theta, double rate, double width, double latchSpeed, double swingRadians, double closeSeconds)
    {
        double spring = -SpringNm(law, theta);
        if (rate > 0) return spring - law.OpeningNmS * rate;
        bool latching = theta <= LatchZoneShare * swingRadians;
        double valve = latching
            ? LatchValveNmS(law, theta, width, latchSpeed)
            : SweepValveNmS(law, theta, swingRadians, closeSeconds);
        return spring - valve * rate;
    }
}
