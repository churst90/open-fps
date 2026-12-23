namespace OpenFPS.Physics;

/// <summary>
/// The fifth-wheel slack's deadband state (docs/TRAILER.md section 4): about 10 mm along and about
/// 0.5 degrees, both starting hypotheses until Cody hears them, taken up when drive and brake reverse.
/// It is a state of the hitch, not random audio, and it does not move the trailer's pose in this stage.
/// </summary>
public struct HitchLashState
{
    /// <summary>Along-hitch slack, metres: starting hypothesis, docs/TRAILER.md section 4.</summary>
    public const float AlongMetres = 0.010f;
    /// <summary>Angular slack, radians: 0.5 degrees, a starting hypothesis, docs/TRAILER.md section 4.</summary>
    public const float AngleRadians = 0.5f * MathF.PI / 180f;
    /// <summary>Longitudinal acceleration needed to seat the slack against a stop, m/s².</summary>
    public const float EngageAccelMps2 = 0.2f;

    /// <summary>Where the slack sits along the hitch, metres, within ±<see cref="AlongMetres"/>.</summary>
    public float OffsetMetres;
    /// <summary>Where the slack sits angularly, radians, within ±<see cref="AngleRadians"/>.</summary>
    public float AngleRadiansNow;
    /// <summary>The stop it is held against: -1 braking, +1 driving, 0 not yet seated.</summary>
    public int Side;
    /// <summary>Smoothed longitudinal acceleration of the tractor, m/s².</summary>
    public float ForwardAccel;
    public float LastForwardSpeed;
    public bool Started;
}

/// <summary>One lash take-up: the speed the slack reaches the opposite stop at and where it landed.</summary>
public readonly record struct HitchTakeUp(float SpeedMetresPerSecond, float OffsetMetres, float AngleRadians);

/// <summary>The lash law: a small deterministic deadband driven by the tractor's own longitudinal acceleration.</summary>
public static class HitchLash
{
    /// <summary>
    /// Updates the deadband from this tick's tractor forward speed. A change of acceleration sign past the
    /// engage threshold takes the slack from one stop to the other and returns the take-up; steady drive
    /// leaves it at the stop with no take-up.
    /// </summary>
    public static bool Update(ref HitchLashState state, float forwardSpeed, float dt, out HitchTakeUp takeUp)
    {
        takeUp = default;
        if (dt <= 0f) return false;
        if (!state.Started)
        {
            state.Started = true;
            state.LastForwardSpeed = forwardSpeed;
            state.ForwardAccel = 0f;
            // Already rolling in drive, the slack rests on the drive face; first pull from rest seats it
            // without a take-up, which is a reversal's clunk only.
            if (forwardSpeed > 0.05f)
            {
                state.Side = 1;
                state.OffsetMetres = HitchLashState.AlongMetres;
                state.AngleRadiansNow = HitchLashState.AngleRadians;
            }
            else if (forwardSpeed < -0.05f)
            {
                state.Side = -1;
                state.OffsetMetres = -HitchLashState.AlongMetres;
                state.AngleRadiansNow = -HitchLashState.AngleRadians;
            }
            return false;
        }
        float raw = (forwardSpeed - state.LastForwardSpeed) / dt;
        state.LastForwardSpeed = forwardSpeed;
        state.ForwardAccel += (raw - state.ForwardAccel) * MathF.Min(1f, dt * 12f);
        int want = state.ForwardAccel >= HitchLashState.EngageAccelMps2 ? 1
                 : state.ForwardAccel <= -HitchLashState.EngageAccelMps2 ? -1 : 0;
        if (want == 0) return false;
        if (state.Side == 0)
        {
            // Seating from the middle for the first pull is not a reversal and makes no take-up.
            state.Side = want;
            state.OffsetMetres = want * HitchLashState.AlongMetres;
            state.AngleRadiansNow = want * HitchLashState.AngleRadians;
            return false;
        }
        if (want == state.Side) return false;
        // Traversing the deadband under the new acceleration: v = sqrt(2 a lash).
        float speed = MathF.Sqrt(2f * MathF.Abs(state.ForwardAccel) * HitchLashState.AlongMetres);
        state.Side = want;
        state.OffsetMetres = want * HitchLashState.AlongMetres;
        state.AngleRadiansNow = want * HitchLashState.AngleRadians;
        takeUp = new HitchTakeUp(speed, state.OffsetMetres, state.AngleRadiansNow);
        return true;
    }
}
