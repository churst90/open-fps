using System.Numerics;

namespace OpenFPS.Physics;

/// <summary>
/// A body let go into water: it goes under, slows under drag and buoyancy, and either comes to rest on the
/// bottom or floats at its draft and bobs there. One law for every body, from its mass, the volume of water it
/// displaces and its mean cross-section; nothing here knows what the body is.
///
/// The body is taken as an upright prism of its displaced volume V over its cross-section A (height H = V/A), so
/// the buoyancy builds up as it sinks in, over its own height: the weight m g down, the buoyancy rho_w g V f up,
/// f the submerged share, and the quadratic drag 0.5 rho_w Cd A f |v| v, with the added mass of the water it
/// carries (Ca rho_w V f) in the inertia. Cd is 0.75, between a sphere's 0.47 and a cube's 1.05 (Hoerner, Fluid-Dynamic
/// Drag, 1965, chapter 3), as a rounded compact body tumbles; Ca is 0.5, the sphere's (Lamb, Hydrodynamics, 1932,
/// section 92). A floating body's heave also loses energy as waves, which is a linear damping at a fraction
/// <see cref="HeaveDamping"/> of critical, an estimate. The terminal speed in water of a body that sinks is
/// sqrt(2 (m - rho_w V) g / (rho_w Cd A)), and a body entering faster than that slows as v = v_t coth(a t + c)
/// (quadratic drag in gravity, Landau and Lifshitz, Fluid Mechanics, section 45).
/// </summary>
public static class Immersion
{
    public const float WaterDensityKgM3 = 1000f;
    public const float DragCoefficient = 0.75f;
    public const float AddedMassCoefficient = 0.5f;
    public const float HeaveDamping = 0.15f;

    /// <summary>The longest step the integration takes, seconds.</summary>
    public const float StepSeconds = 1f / 240f;

    /// <summary>The longest a body is followed: whatever is not still by then is taken as at rest where it is.</summary>
    public const float LongestSeconds = 60f;

    /// <summary>A body as the water sees it: its mass, the volume of water it displaces and its mean cross-section.</summary>
    public readonly record struct Body(float MassKg, float VolumeM3, float AreaM2)
    {
        /// <summary>Its density, against water's 1000: more than that sinks.</summary>
        public float DensityKgM3 => MassKg / MathF.Max(1e-9f, VolumeM3);
        public bool Sinks => DensityKgM3 > WaterDensityKgM3;
        /// <summary>The height of the prism it is taken as.</summary>
        public float HeightMetres => VolumeM3 / MathF.Max(1e-9f, AreaM2);
        /// <summary>The speed it falls through water at, steady: zero for one that floats.</summary>
        public float TerminalMetresPerSecond(float gravity)
            => Sinks ? MathF.Sqrt(2f * (MassKg - WaterDensityKgM3 * VolumeM3) * gravity / (WaterDensityKgM3 * DragCoefficient * AreaM2)) : 0f;
    }

    /// <summary>Where a body in water is: its middle, its velocity, and whether it has stopped (on the bottom, or at its draft).</summary>
    public struct State
    {
        public Vector3 Position, Velocity;
        public bool AtRest, Floating;
        /// <summary>Seconds it has been nearly still where it would stay afloat.</summary>
        public float StillSeconds;
        /// <summary>Seconds since it entered.</summary>
        public float Seconds;
    }

    /// <summary>A body arriving at the surface <paramref name="surfaceY"/>, its underside touching it, with this velocity.</summary>
    public static State Enter(in Body body, Vector3 at, float surfaceY, Vector3 velocity)
        => new() { Position = new Vector3(at.X, surfaceY + 0.5f * body.HeightMetres, at.Z), Velocity = velocity };

    /// <summary>The middle's height at which it floats, if it floats: its draft is its density's share of its height.</summary>
    public static float FloatingY(in Body body, float surfaceY)
        => surfaceY - body.DensityKgM3 / WaterDensityKgM3 * body.HeightMetres + 0.5f * body.HeightMetres;

    /// <summary>
    /// Advances a body by <paramref name="seconds"/>, in steps of at most <see cref="StepSeconds"/>. The bottom is the
    /// height its underside cannot go below (NaN for none); a body that reaches it stops there, soft as mud, and
    /// one that floats is at rest once it has been still at its draft for a second.
    /// </summary>
    public static void Step(ref State s, in Body body, float surfaceY, float bottomY, float gravity, float seconds)
    {
        if (s.AtRest) return;
        float height = body.HeightMetres;
        for (float left = seconds; left > 1e-6f; left -= StepSeconds)
        {
            float dt = MathF.Min(StepSeconds, left);
            s.Seconds += dt;
            // How much of it is under: its underside below the surface, over its height.
            float under = surfaceY - (s.Position.Y - 0.5f * height);
            float share = Math.Clamp(under / height, 0f, 1f);
            float speed = s.Velocity.Length();
            float inertia = body.MassKg + AddedMassCoefficient * WaterDensityKgM3 * body.VolumeM3 * share;
            var force = new Vector3(0f, -body.MassKg * gravity + WaterDensityKgM3 * gravity * body.VolumeM3 * share, 0f);
            force -= 0.5f * WaterDensityKgM3 * DragCoefficient * body.AreaM2 * share * speed * s.Velocity;
            if (!body.Sinks && share > 0f)
            {
                // The heave's radiation damping at a share of critical: 2 zeta sqrt(k M), k the waterplane's stiffness.
                float stiffness = WaterDensityKgM3 * gravity * body.AreaM2;
                force -= 2f * HeaveDamping * MathF.Sqrt(stiffness * inertia) * s.Velocity;
            }
            s.Velocity += force / inertia * dt;
            s.Position += s.Velocity * dt;

            if (!float.IsNaN(bottomY) && s.Position.Y - 0.5f * height <= bottomY)
            {
                s.Position.Y = bottomY + 0.5f * height;
                s.Velocity = Vector3.Zero;
                s.AtRest = true;
                s.Floating = false;
                return;
            }
        }
        if (!body.Sinks)
        {
            float rest = FloatingY(body, surfaceY);
            bool still = s.Velocity.LengthSquared() < 0.01f * 0.01f && MathF.Abs(s.Position.Y - rest) < 0.002f;
            s.StillSeconds = still ? s.StillSeconds + seconds : 0f;
            if (s.StillSeconds >= 1f || s.Seconds >= LongestSeconds)
            {
                s.Position.Y = rest; s.Velocity = Vector3.Zero; s.AtRest = true; s.Floating = true;
            }
        }
        else if (s.Seconds >= LongestSeconds) { s.Velocity = Vector3.Zero; s.AtRest = true; }
    }

    /// <summary>
    /// The time a body that sinks takes to fall <paramref name="depth"/> metres in water, all of it under, from a
    /// downward <paramref name="speed"/>: the closed form of quadratic drag in gravity (Landau and Lifshitz, section 45).
    /// With k = rho_w Cd A / (2 M) over the inertia M (the mass and half the displaced water's), g' the net weight over
    /// M, v_t = sqrt(g'/k) and a = sqrt(g' k): above terminal v = v_t coth(a t + c) and the depth
    /// z = ln(sinh(a t + c) / sinh c) / k; below it the tanh and cosh forms. Seconds.
    /// </summary>
    public static float FallSeconds(in Body body, float speed, float depth, float gravity)
    {
        double inertia = body.MassKg + AddedMassCoefficient * WaterDensityKgM3 * body.VolumeM3;
        double net = (body.MassKg - WaterDensityKgM3 * body.VolumeM3) * gravity;
        double k = 0.5 * WaterDensityKgM3 * DragCoefficient * body.AreaM2 / inertia;
        double g = net / inertia;
        double vt = Math.Sqrt(g / k), a = Math.Sqrt(g * k);
        double z = depth * k;
        if (speed > vt)
        {
            double c = Math.Atanh(vt / speed);
            return (float)((Math.Asinh(Math.Sinh(c) * Math.Exp(z)) - c) / a);
        }
        double c2 = Math.Atanh(Math.Min(0.999999, speed / vt));
        return (float)((Math.Acosh(Math.Cosh(c2) * Math.Exp(z)) - c2) / a);
    }
}
