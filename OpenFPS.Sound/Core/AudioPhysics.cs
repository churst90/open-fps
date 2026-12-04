using System.Numerics;

namespace OpenFPS.Sound.Core;

/// <summary>Audio physics with no FMOD or Steam Audio state: the speed of sound, Doppler, air
/// absorption.</summary>
public static class AudioPhysics
{
    /// <summary>Default speed of sound in air, m/s (~20 °C).</summary>
    public const float SpeedOfSound = OpenFPS.Acoustics.AcousticConstants.SpeedOfSound;

    /// <summary>Speed of sound in dry air, m/s: the air's own law (<see cref="OpenFPS.Materials.Air.SpeedOfSound"/>),
    /// so a bullet's crack and the mix's Doppler and delays hear one air (the mix had the linear fit
    /// 331.3 + 0.606·T, 0.2 % fast at 40 °C). About 4 % across −20 to +40 °C, shifting every Doppler
    /// factor the same way.</summary>
    /// <param name="celsius">Air temperature. Clamped, so a map's temperature in the wrong units cannot
    /// take the mix off the end of the weather.</param>
    public static float SpeedOfSoundAt(float celsius)
        => new OpenFPS.Materials.Air(Math.Clamp(celsius, -60f, 60f), OpenFPS.Materials.Air.Reference.PressureMb).SpeedOfSound;

    /// <summary>
    /// Doppler pitch multiplier, f' = f · (c − v_listener·û) / (c − v_source·û), û from source to
    /// listener; above 1 closing. For Steam Audio voices, whose 2D channels bypass FMOD's Doppler; a
    /// native-3D fallback voice keeps FMOD's and must not use this too.
    /// </summary>
    /// <param name="listenerPos">Listener position.</param>
    /// <param name="listenerVel">Listener velocity, m/s.</param>
    /// <param name="sourcePos">Source position.</param>
    /// <param name="sourceVel">Source velocity, m/s.</param>
    /// <param name="scale">Exaggeration factor (1 = physically correct, matches FMOD's dopplerscale).</param>
    /// <param name="speedOfSound">m/s.</param>
    /// <param name="min">Lowest factor returned.</param>
    /// <param name="max">Highest factor returned.</param>
    public static float DopplerFactor(
        Vector3 listenerPos, Vector3 listenerVel,
        Vector3 sourcePos, Vector3 sourceVel,
        float scale = 1f, float speedOfSound = SpeedOfSound,
        float min = 0.5f, float max = 2.0f)
    {
        Vector3 d = listenerPos - sourcePos;
        float dist = d.Length();
        if (dist < 1e-4f || speedOfSound <= 1e-3f) return 1f;
        Vector3 u = d / dist;

        float vL = Vector3.Dot(listenerVel, u);
        float vS = Vector3.Dot(sourceVel, u);

        // Below the speed of sound, so the factor cannot blow up or go negative.
        float lim = speedOfSound * 0.95f;
        vL = Math.Clamp(vL, -lim, lim);
        vS = Math.Clamp(vS, -lim, lim);

        float factor = (speedOfSound - vL) / (speedOfSound - vS);
        if (scale != 1f) factor = 1f + (factor - 1f) * scale;
        return Math.Clamp(factor, min, max);
    }

    /// <summary>
    /// Where the sound reaching the listener now left a moving source, and how long ago, s: the emission
    /// time c·Δ = |L − P(t − Δ)| (Rienstra and Hirschberg, An Introduction to Acoustics, eq. 9.19), the
    /// source carried back in a straight line at its present velocity. A still source is where it is.
    /// Approaching, the point is further back than the source; going away, nearer.
    /// </summary>
    /// <param name="listenerPos">The listener now.</param>
    /// <param name="sourcePos">The source now.</param>
    /// <param name="sourceVel">The source's velocity, m/s; held under Mach 0.95, as the Doppler factor is.</param>
    /// <param name="speedOfSound">m/s.</param>
    public static (Vector3 Point, float Seconds) Emission(Vector3 listenerPos, Vector3 sourcePos, Vector3 sourceVel,
                                                         float speedOfSound = SpeedOfSound)
    {
        Vector3 d = listenerPos - sourcePos;
        float c = MathF.Max(1f, speedOfSound);
        float v2 = sourceVel.LengthSquared();
        if (v2 < 1e-6f) return (sourcePos, d.Length() / c);
        float lim = 0.95f * c;
        if (v2 > lim * lim) { sourceVel *= lim / MathF.Sqrt(v2); v2 = lim * lim; }
        // (c² − v²)Δ² − 2(d·v)Δ − d² = 0, the positive root.
        float dv = Vector3.Dot(d, sourceVel), k = c * c - v2;
        float lag = (dv + MathF.Sqrt(dv * dv + k * d.LengthSquared())) / k;
        return (sourcePos - sourceVel * lag, lag);
    }

    /// <summary>
    /// The pressure a moving compact source gains toward where it heads, against the same source still at
    /// the point the sound left: (1 − M cos θ)^-2, θ seen from that point. The far field of a moving point
    /// volume source and of a moving point force alike (Rienstra and Hirschberg, eqs. 9.20 and 9.24); one
    /// power is the time compression the Doppler pitch already plays, the other is not heard without it.
    /// Head on, about ±0.7 dB at 50 km/h, +4.8 and −3.8 dB at 300.
    /// </summary>
    /// <param name="listenerPos">The listener now.</param>
    /// <param name="emittedAt">Where the sound left (<see cref="Emission"/>).</param>
    /// <param name="sourceVel">The source's velocity, m/s.</param>
    /// <param name="speedOfSound">m/s.</param>
    public static float ConvectiveGain(Vector3 listenerPos, Vector3 emittedAt, Vector3 sourceVel,
                                       float speedOfSound = SpeedOfSound)
    {
        Vector3 d = listenerPos - emittedAt;
        float len = d.Length();
        if (len < 1e-4f || speedOfSound <= 1e-3f) return 1f;
        float mr = Math.Clamp(Vector3.Dot(sourceVel, d) / (len * speedOfSound), -0.95f, 0.95f);
        float k = 1f / (1f - mr);
        return k * k;
    }

}
