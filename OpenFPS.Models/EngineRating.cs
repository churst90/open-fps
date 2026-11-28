using OpenFPS.Sound;

namespace OpenFPS.Models;

/// <summary>
/// Where an engine's rev range runs from and to, read from the preset's own data: the idle it settles at, and the
/// rated speed, the speed of greatest power. RWTUV's propulsion curves are keyed on nnorm = (n - idle) / (rated -
/// idle) (report PR SE/652/03, section 3), and the engine data holds idle, redline and peak torque but no rated
/// speed, so it is found where the physics' own torque curve (<see cref="OpenFPS.Physics.VehicleStep.TorqueFraction"/>,
/// the one that drives the car) makes the most power.
/// </summary>
public static class EngineRating
{
    /// <summary>Rated speed, rpm: where torque times speed peaks between idle and redline.</summary>
    public static float RatedRpm(EngineProfile e)
    {
        var m = e.Mechanics;
        float best = m.IdleRpm, bestPower = 0f;
        for (float rpm = m.IdleRpm; rpm <= m.RedlineRpm; rpm += 10f)
        {
            float p = OpenFPS.Physics.VehicleStep.TorqueFraction(rpm, m) * rpm;
            if (p > bestPower) { bestPower = p; best = rpm; }
        }
        return best;
    }

    /// <summary>Rated power, kilowatts, from the same curve.</summary>
    public static float RatedKilowatts(EngineProfile e)
    {
        float rpm = RatedRpm(e);
        return e.Mechanics.PeakTorqueNm * OpenFPS.Physics.VehicleStep.TorqueFraction(rpm, e.Mechanics) * rpm * 2f * MathF.PI / 60f / 1000f;
    }

    /// <summary>The engine speed at a normalised speed, rpm.</summary>
    public static float RpmAt(EngineProfile e, float nnorm)
        => e.IdleRpm + nnorm * (RatedRpm(e) - e.IdleRpm);
}
