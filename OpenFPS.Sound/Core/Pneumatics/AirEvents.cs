namespace OpenFPS.Sound.Core.Pneumatics;

/// <summary>
/// The air valves' decisions from a vehicle's speed history, with no sound of their own: when the service
/// chambers release and how hard, when the spring brakes set and release, when the doors open, close and
/// kneel. A value type so a tractor and a trailer can each run it from the same speed history without
/// sharing state (docs/TRAILER.md section 4: one pressure model, two output points).
/// </summary>
public struct AirEventState
{
    public float LastSpeed;
    public float Accel;
    public float BrakedSeconds;
    public float StoppedSeconds;
    public float PeakBrake;
    public bool Parked;
    public bool DoorsOpen;
    public bool Holding;
}

/// <summary>What the valves did on one update: port fractions to vent (zero for none).</summary>
public struct AirEventActions
{
    /// <summary>Service release fraction, 0 when nothing released; the caller scales the reservoir pressure.</summary>
    public float ServiceRelease;
    /// <summary>Parking valve fraction, 0 when nothing vented (one for setting, 0.35 for releasing).</summary>
    public float Parking;
    public bool Kneel;
    public bool DoorOpen;
    public bool DoorClose;
}

/// <summary>
/// The deterministic valve sequence drawn from speed alone: brake and release, hold at rest, then spring
/// brakes, kneel and doors at a stop that takes passengers, and a dab's release while rolling. A pure
/// function of the state and the smoothed speed, so the tractor and the trailer part can each derive the
/// same service-release events from the same motion.
/// </summary>
public static class AirEvents
{
    /// <summary>m/s²: a foot on the pedal. Lifting off at city speed is a few tenths; at 0.45 the
    /// brakes hissed slowing for every corner on the racing line.</summary>
    public const float BrakingDecel = 0.7f;
    /// <summary>What full service pressure stops a vehicle at, m/s². The chambers hold a pressure in
    /// proportion to the braking asked for, and a release vents what they hold.</summary>
    public const float FullServiceDecel = 6.0f;
    /// <summary>How long after coming to rest at a bus stop the spring brakes go on.</summary>
    public const float ParkAfterSeconds = 1.2f;

    public static void Update(ref AirEventState state, float speed, float dt, bool servingStop,
                              out AirEventActions actions)
    {
        actions = default;
        if (dt <= 0f) return;
        float accel = (speed - state.LastSpeed) / dt;
        state.LastSpeed = speed;
        state.Accel += (accel - state.Accel) * MathF.Min(1f, dt * 6f);
        bool moving = speed > 0.15f;
        bool braking = moving && state.Accel < -BrakingDecel;
        if (braking)
        {
            state.BrakedSeconds += dt;
            state.PeakBrake = MathF.Max(state.PeakBrake, -state.Accel);
        }
        else if (!moving && state.BrakedSeconds > 0.25f)
        {
            // Came to rest on the brake: the driver keeps a foot on it. Nothing vents until the pedal
            // comes up — pulling away, or the spring brakes going on at a bus stop.
            state.Holding = true;
            state.BrakedSeconds = 0f;
        }
        else if (state.BrakedSeconds > 0.25f)
        {
            // A dab while rolling: the pedal comes up and the chambers exhaust what they held.
            ReleaseService(ref state, ref actions);
            state.BrakedSeconds = 0f;
        }
        else state.BrakedSeconds = 0f;

        if (!moving)
        {
            state.StoppedSeconds += dt;
            // Only at a stop that takes passengers: parking, kneeling and opening the doors at every
            // junction made each give-way on the city end in a long blow of air.
            if (!state.Parked && servingStop && state.StoppedSeconds > ParkAfterSeconds)
            {
                state.Parked = true;
                if (state.Holding) ReleaseService(ref state, ref actions); // foot off the pedal as the springs take it
                actions.Parking = 1f;                                      // spring brakes: the chambers dump
                actions.Kneel = true;
                actions.DoorOpen = true;
                state.DoorsOpen = true;
            }
        }
        else
        {
            if (state.Parked)
            {
                // Moving off: doors shut, then the park brake off, a shorter hiss (only the control
                // line vents while the springs are pushed back).
                if (state.DoorsOpen) { actions.DoorClose = true; state.DoorsOpen = false; }
                actions.Parking = 0.35f;
                state.Parked = false;
            }
            else if (state.Holding) ReleaseService(ref state, ref actions); // off the brake and away
            state.StoppedSeconds = 0f;
        }
    }

    /// <summary>The service chambers exhausting through the quick-release valve, at the pressure the braking
    /// put in them: a gentle stop is a quarter of full service and a quiet "pssht".</summary>
    private static void ReleaseService(ref AirEventState state, ref AirEventActions actions)
    {
        actions.ServiceRelease = Math.Clamp(state.PeakBrake / FullServiceDecel, 0.1f, 1f);
        state.PeakBrake = 0f;
        state.Holding = false;
    }
}
