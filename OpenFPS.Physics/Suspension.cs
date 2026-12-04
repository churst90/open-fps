namespace OpenFPS.Physics;

/// <summary>
/// A vehicle's body on its springs (docs/VEHICLE_PARTS.md stage 2): each wheel a mass under a spring and a
/// damper, standing on its tyre's own spring, and the body over them free to heave, pitch and roll. What each
/// tyre presses on the road comes out of it, so a wheel that drops off a kerb carries less, one that leaves
/// the ground carries nothing, and a landing loads the tyres and squeezes the bump stops.
///
/// <para>Per wheel (a quarter car: Gillespie, Fundamentals of Vehicle Dynamics, 1992, chapter 5), heights in
/// metres, Y up, the compression c positive closing the spring:</para>
///
///   tyre   Ft = kt max(0, ground - zw)
///   spring Fs = preload + k c + damper(dc/dt) + stops + anti-roll bar
///   wheel  mu d2zw/dt2 = Ft - Fs - mu g
///
/// <para>and the body, with the wheel at x forward of and y right of the centre of gravity:</para>
///
///   ms d2Z/dt2 = sum Fs - ms g
///   Iyy d2(theta)/dt2 = sum Fs x - ms g xs + m ax h      (nose up)
///   Ixx d2(phi)/dt2   = sum Fs y - ms g ys + m ay h      (right side up)
///
/// <para>The accelerations' moments are the whole mass's, as <see cref="WheelDynamics.Loads"/> takes them, and
/// each axle's share of the roll stiffness is the share of the lateral transfer that method gives it, so a
/// steady corner loads the wheels as it did before. The inertias are the NHTSA measurements' ratios
/// (Heydinger et al., SAE 1999-01-1336): pitch 0.95 of yaw, roll 0.20 m t^2, less the wheels' own share.</para>
///
/// <para>A wheel follows its tyre's circle, not the ray under its centre: it drops off an edge at once but
/// climbs one only as fast as a circle of its radius rolls up it.</para>
/// </summary>
public sealed class Suspension
{
    /// <summary>The largest share of a cycle of the fastest motion one step may take, radians of phase:
    /// semi-implicit Euler is stable to 2 and accurate well under it.</summary>
    public const float PhasePerStep = 0.25f;

    /// <summary>Pitch inertia over yaw inertia (0.91 to 0.975 across the NHTSA classes), and roll inertia over
    /// the mass times the track squared (0.19 to 0.21): Heydinger et al. 1999, via the PSU ME481 notes.</summary>
    public const float PitchOverYaw = 0.95f, RollOverMassTrackSquared = 0.20f;

    public struct Corner
    {
        /// <summary>Forward of and right of the centre of gravity, metres.</summary>
        public float X, Y;
        public int Axle;
        public float Radius;
        /// <summary>Spring, tyre, and anti-roll bar rates, N/m; damping in bump and rebound, N s/m.</summary>
        public float K, Kt, Kbar, Bump, Rebound;
        /// <summary>The wheel's own mass, kg, and what the spring holds standing at standard gravity, N.</summary>
        public float Mass, Preload, Standing;
        public float BumpTravel, ReboundTravel;
        /// <summary>The tyre's squeeze standing, metres: the spring's zero is set by it.</summary>
        public float Squeeze;
        /// <summary>The other wheel on its axle, or -1.</summary>
        public int Partner;

        // ── State ──
        /// <summary>The bottom of the unloaded tyre, and how fast it rises, m and m/s.</summary>
        public float Z, Vz;
        /// <summary>The ground the tyre meets this step and the last, metres.</summary>
        public float Ground, GroundWas;
        /// <summary>Compression and its speed at the end of the last step; the tyre's mean force over it.</summary>
        public float Compression, CompressionSpeed, TyreForce;
    }

    public Corner[] Corners { get; }
    public float SprungMass { get; }
    public float PitchInertia { get; }
    public float RollInertia { get; }
    /// <summary>Where the sprung mass's weight acts, forward and right of the centre of gravity, metres.</summary>
    public float SprungX { get; }
    public float SprungY { get; }
    /// <summary>A single track (a motorcycle): it does not roll on springs.</summary>
    public bool SingleTrack { get; }

    /// <summary>The body: the height of the point over the centre of gravity, nose-up pitch and right-up roll.</summary>
    public float Z, Vz, Pitch, PitchRate, Roll, RollRate;
    public bool Settled { get; private set; }

    private readonly float _mass, _height, _fastest;

    public Suspension(WheelDynamics body)
    {
        var chassis = body.Chassis;
        var spec = chassis.Suspension;
        float g0 = Earth.StandardGravity;
        _mass = body.Mass;
        _height = chassis.CentreOfGravityHeightMetres;
        var axles = chassis.Axles;
        var wheels = body.Wheels;
        Corners = new Corner[wheels.Length];
        float sprung = 0f, sx = 0f, sy = 0f, wheelPitch = 0f, wheelRoll = 0f, trackSum = 0f;
        int tracks = 0;
        for (int i = 0; i < wheels.Length; i++)
        {
            var w = wheels[i];
            var axle = axles[w.Axle];
            float mu = spec.UnsprungShare * w.StaticLoad / g0;
            float pre = w.StaticLoad - mu * g0;
            float hz = body.IsFrontAxle(w.Axle) ? spec.FrontRideHz : spec.RearRideHz;
            float omega = 2f * MathF.PI * hz;
            float k = omega * omega * pre / g0;
            float c = 2f * spec.DampingRatio * MathF.Sqrt(k * pre / g0);
            float bump = 2f * c / (1f + spec.ReboundOverBump);
            float kt = spec.TyreRateNPerMetre * Math.Max(1, axle.TyresPerWheel);
            Corners[i] = new Corner
            {
                X = w.X, Y = w.Y, Axle = w.Axle, Radius = w.Radius,
                K = k, Kt = kt, Bump = bump, Rebound = spec.ReboundOverBump * bump,
                Mass = mu, Preload = pre, Standing = w.StaticLoad,
                BumpTravel = spec.BumpTravelMetres, ReboundTravel = spec.ReboundTravelMetres,
                Squeeze = w.StaticLoad / kt, Partner = -1, TyreForce = w.StaticLoad,
            };
            sprung += pre / g0; sx += pre * w.X; sy += pre * w.Y;
            wheelPitch += mu * w.X * w.X; wheelRoll += mu * w.Y * w.Y;
        }
        SprungMass = MathF.Max(1f, sprung);
        SprungX = sx / (SprungMass * g0);
        SprungY = sy / (SprungMass * g0);

        // Anti-roll bars: each two-wheeled axle's roll stiffness, with its tyres in series, is its share of the
        // whole. The whole is the roll gradient's, or where none is given (or the springs alone are already
        // stiffer) the least that keeps every axle's share without a bar pulling the wrong way.
        SingleTrack = true;
        float needed = 0f;
        for (int k = 0; k < axles.Length; k++)
        {
            if (!Pair(k, out int l, out int r)) continue;
            SingleTrack = false;
            float t = axles[k].TrackMetres;
            trackSum += t; tracks++;
            Corners[l].Partner = r; Corners[r].Partner = l;
            float share = body.RollShareOf(k);
            if (share <= 0f) continue;
            float springs = Series(Corners[l].K * t * t / 2f, Corners[l].Kt * t * t / 2f);
            needed = MathF.Max(needed, springs / share);
        }
        if (spec.RollGradientDegPerG is float gradient && gradient > 0f)
            needed = MathF.Max(needed, _mass * g0 * _height / (gradient * MathF.PI / 180f));
        for (int k = 0; k < axles.Length; k++)
        {
            if (!Pair(k, out int l, out int r)) continue;
            float t = axles[k].TrackMetres;
            float tyres = Corners[l].Kt * t * t / 2f;
            float want = MathF.Min(body.RollShareOf(k) * needed, 0.95f * tyres);
            float atSprings = want > 0f ? 1f / (1f / want - 1f / tyres) : 0f;
            float bar = MathF.Max(0f, atSprings / (t * t) - Corners[l].K / 2f);
            Corners[l].Kbar = Corners[r].Kbar = bar;
        }

        PitchInertia = MathF.Max(1f, PitchOverYaw * body.YawInertia - wheelPitch);
        float track = tracks > 0 ? trackSum / tracks : 0f;
        RollInertia = MathF.Max(1f, RollOverMassTrackSquared * _mass * track * track - wheelRoll);

        // The fastest motion: a wheel on its tyre and spring, or on a bump stop squeezed past solid.
        float fastest = 0f;
        foreach (var c in Corners)
        {
            float stop = 4f * spec.StopLoadFactor * c.Standing / spec.StopMetres;
            fastest = MathF.Max(fastest, MathF.Sqrt((c.Kt + c.K + 2f * c.Kbar + stop) / MathF.Max(0.1f, c.Mass)));
        }
        _fastest = fastest;
        _stopMetres = spec.StopMetres;
        _stopFactor = spec.StopLoadFactor;

        bool Pair(int axle, out int left, out int right)
        {
            left = right = -1;
            for (int i = 0; i < wheels.Length; i++)
            {
                if (wheels[i].Axle != axle) continue;
                if (left < 0) left = i; else right = i;
            }
            return right >= 0 && axles[axle].TrackMetres > 0f;
        }
    }

    private readonly float _stopMetres, _stopFactor;

    private static float Series(float a, float b) => a > 0f && b > 0f ? a * b / (a + b) : 0f;

    /// <summary>The height of the body's point over wheel <paramref name="i"/>.</summary>
    private float BodyAt(in Corner c) => Z + c.X * Pitch + c.Y * Roll;

    /// <summary>
    /// Stands it still on <paramref name="ground"/> (each wheel's), the body on the plane through them and each
    /// wheel where its standing load puts it, with nothing moving.
    /// </summary>
    public void Settle(ReadOnlySpan<float> ground, float pitch, float roll)
    {
        Pitch = pitch;
        Roll = SingleTrack ? 0f : roll;
        float sum = 0f;
        for (int i = 0; i < Corners.Length; i++) sum += ground[i] - Corners[i].X * Pitch - Corners[i].Y * Roll;
        Z = sum / Math.Max(1, Corners.Length);
        Vz = PitchRate = RollRate = 0f;
        for (int i = 0; i < Corners.Length; i++)
        {
            ref var c = ref Corners[i];
            c.Ground = c.GroundWas = ground[i];
            c.Z = ground[i] - c.Squeeze;
            c.Vz = 0f;
            c.Compression = c.Z - BodyAt(c) + c.Squeeze;
            c.CompressionSpeed = 0f;
            c.TyreForce = c.Standing;
        }
        Settled = true;
    }

    /// <summary>
    /// Where a wheel's tyre meets the ground this step: <paramref name="under"/> is the ground under its centre,
    /// <paramref name="moved"/> how far it rolled. It drops at once; it climbs only as steeply as a circle of its
    /// radius meets an edge of the height still left, tan a = sqrt(2 R h - h^2) / (R - h).
    /// </summary>
    public float Follow(int i, float under, float moved)
    {
        ref var c = ref Corners[i];
        float was = c.Ground;
        if (under <= was) return under;
        float h = under - was;
        if (h >= c.Radius) return under;
        float slope = MathF.Sqrt(MathF.Max(0f, 2f * c.Radius * h - h * h)) / (c.Radius - h);
        return was + MathF.Min(h, MathF.Abs(moved) * slope);
    }

    /// <summary>
    /// One step of <paramref name="dt"/>: each wheel meets <paramref name="ground"/> (where its tyre meets the
    /// road at the end of the step; it is met in a line from the last), in <paramref name="gravity"/>, with the
    /// body accelerating <paramref name="ax"/> forward and <paramref name="ay"/> to the right. Leaves each
    /// wheel's mean tyre force over the step in <see cref="Corner.TyreForce"/>.
    /// </summary>
    public void Step(float dt, ReadOnlySpan<float> ground, float gravity, float ax, float ay)
    {
        if (dt <= 0f) return;
        int n = Math.Clamp((int)MathF.Ceiling(_fastest * dt / PhasePerStep), 1, 256);
        float h = dt / n;
        int count = Corners.Length;
        for (int i = 0; i < count; i++)
        {
            ref var c = ref Corners[i];
            c.GroundWas = c.Ground;
            c.Ground = ground[i];
            c.TyreForce = 0f;
        }
        Span<float> spring = stackalloc float[count];
        for (int s = 1; s <= n; s++)
        {
            float f = (float)s / n;
            for (int i = 0; i < count; i++)
            {
                ref var c = ref Corners[i];
                float zb = BodyAt(c);
                float vb = Vz + c.X * PitchRate + c.Y * RollRate;
                c.Compression = c.Z - zb + c.Squeeze;
                c.CompressionSpeed = c.Vz - vb;
            }
            float lift = 0f, pitching = 0f, rolling = 0f;
            for (int i = 0; i < count; i++)
            {
                ref var c = ref Corners[i];
                float force = c.Preload + c.K * c.Compression
                            + c.CompressionSpeed * (c.CompressionSpeed > 0f ? c.Bump : c.Rebound)
                            + Stop(c.Compression - c.BumpTravel, c.Standing) - Stop(-c.ReboundTravel - c.Compression, c.Standing);
                if (c.Partner >= 0) force += c.Kbar * (c.Compression - Corners[c.Partner].Compression);
                spring[i] = force;
                lift += force; pitching += force * c.X; rolling += force * c.Y;
            }
            for (int i = 0; i < count; i++)
            {
                ref var c = ref Corners[i];
                float road = c.GroundWas + (c.Ground - c.GroundWas) * f;
                float tyre = c.Kt * MathF.Max(0f, road - c.Z);
                c.TyreForce += tyre / n;
                c.Vz += h * ((tyre - spring[i]) / MathF.Max(0.1f, c.Mass) - gravity);
                c.Z += h * c.Vz;
            }
            Vz += h * (lift / SprungMass - gravity);
            PitchRate += h * (pitching - SprungMass * gravity * SprungX + _mass * ax * _height) / PitchInertia;
            if (!SingleTrack) RollRate += h * (rolling - SprungMass * gravity * SprungY + _mass * ay * _height) / RollInertia;
            Z += h * Vz;
            Pitch += h * PitchRate;
            Roll += h * RollRate;
        }
        for (int i = 0; i < count; i++)
        {
            ref var c = ref Corners[i];
            c.Compression = c.Z - BodyAt(c) + c.Squeeze;
            c.CompressionSpeed = c.Vz - (Vz + c.X * PitchRate + c.Y * RollRate);
        }
    }

    /// <summary>A stop squeezed <paramref name="e"/> metres: <see cref="SuspensionSpec.StopLoadFactor"/> times the
    /// standing load at <see cref="SuspensionSpec.StopMetres"/>, as the square of the squeeze, solid past twice it.</summary>
    private float Stop(float e, float standing)
    {
        if (e <= 0f) return 0f;
        float load = _stopFactor * standing;
        float u = e / _stopMetres;
        return u <= 2f ? load * u * u : load * (4f + 4f * (u - 2f));
    }
}
