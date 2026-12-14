using System.Numerics;

namespace OpenFPS.Physics;

/// <summary>
/// The walk's one law (it was the stride accumulator's, which now reads it here): how far a body travels between footfalls.
/// The pose of a walking body reads the same step, so the feet that are seen to fall are the feet that are heard to.
/// </summary>
public static class Gait
{
    /// <summary>Hip height on a 1.8 m body, metres: the one number the gait is built on (a leg is a pendulum).</summary>
    public const float LegLengthMetres = 0.95f;

    /// <summary>Slowest step a body takes while it is still moving under its own feet, metres.</summary>
    public const float MinStepLength = 0.3f;

    /// <summary>A person's hip height as a share of their stature: Drillis and Contini (1966), the greater trochanter at
    /// 0.530 H. On 1.8 m it is 0.954, the <see cref="LegLengthMetres"/> the law was first written for.</summary>
    public const float HipHeightShare = 0.53f;

    /// <summary>The leg of a person this tall, metres: what their own step is measured against.</summary>
    public static float LegOf(float statureMetres) => HipHeightShare * statureMetres;

    /// <summary>
    /// How far a body travels between footfalls at a given speed, metres: half a stride by Alexander's dynamic similarity,
    /// stride / L = 2.3 (v² / gL)^0.3 (Alexander 1976, "Estimates of speeds of dinosaurs") on the 0.95 m reference leg.
    /// At 4.5 m/s that is 1.38 m, 3.3 a second; at 7.2 m/s 1.82 m, 4.0 a second.
    /// A body with another leg steps in proportion to it: stride per leg length is the one number at a speed (1.43 legs at
    /// 1.4 m/s, inside the 1.3 to 1.5 that people walk at, Inman, Ralston and Todd 1981, "Human Walking"), and the cadence
    /// follows as speed over step. On a fixed step the short and heavy bodies swung the thigh 31 to 36 degrees against 19 on
    /// the tallest, which stretched the skin of their hips and knees into a long thin back leg.
    /// </summary>
    public static float StepLength(float speedMps, float legMetres = LegLengthMetres)
    {
        float v = MathF.Max(0.15f, speedMps);
        float froude = v * v / (Earth.StandardGravity * LegLengthMetres);
        float stride = 2.3f * MathF.Pow(froude, 0.3f) * LegLengthMetres;
        return MathF.Max(MinStepLength, 0.5f * stride * legMetres / LegLengthMetres);
    }
}

/// <summary>
/// How a person's parts are turned from the standing plan (docs/PHYSICS_BOUNDARY.md 18.16): one rotation for each part from
/// its parent's frame, about the joint, and how far the hips are lowered. A pose is only angles; <see cref="Place"/> puts
/// the parts of a body in the world from it, and the ragdoll's drive holds them there.
/// </summary>
public sealed class BodyPose
{
    /// <summary>The rotation of each part from its parent's frame (the hips: from the world's upright, facing north).</summary>
    public readonly Quaternion[] Joint = new Quaternion[BodyPlan.Count];

    /// <summary>How far the hips are above where they stand, metres; negative lowers them.</summary>
    public float HipsLift;

    public BodyPose() { Reset(); }

    public void Reset()
    {
        for (int i = 0; i < Joint.Length; i++) Joint[i] = Quaternion.Identity;
        HipsLift = 0f;
    }

    /// <summary>Standing, arms hanging.</summary>
    public static BodyPose Standing() => new();

    private const float MaxSwing = 40f * MathF.PI / 180f;
    private const float HipExtension = 20f * MathF.PI / 180f;

    private static Quaternion About(Vector3 axis, float radians) => Quaternion.CreateFromAxisAngle(axis, radians);

    /// <summary>
    /// A person walking at a given stride phase (0..1 is one stride, two steps), the step between footfalls a given length.
    /// Compass gait with the knee's swing: each thigh swings by the angle that puts its foot a step apart from the other's with
    /// straight legs (sin A = step / 2 leg), the hips rise and fall as the stance leg turns over (leg length times the cosine
    /// of its angle), the knee bends about 60 degrees through the swing and about 5 in stance (Winter 2009, ch. 9: the knee
    /// peaks near 60 in swing; the shape here is a squared cosine, an approximation), and each arm swings against its leg at
    /// half the thigh's angle with the elbow held at 25 degrees (an assumption; Murray 1967 measured a wider swing at speed).
    /// </summary>
    public static BodyPose Walking(float phase, float stepMetres, float heightMetres = BodyConstants.PersonHeight)
    {
        var p = new BodyPose();
        float leg = 0.530f * heightMetres;
        float a = MathF.Asin(Math.Clamp(stepMetres / (2f * leg), 0f, 0.95f));
        float phi = 2f * MathF.PI * phase;
        const float knee = 60f * MathF.PI / 180f, stanceKnee = 5f * MathF.PI / 180f, elbow = 25f * MathF.PI / 180f;
        var x = Vector3.UnitX;
        // The hip extends back only 20 degrees (Kapandji 2010), so at a run's long steps the swing is not about the vertical:
        // it is shifted forward until the back leg's angle is the hip's limit, and the front leg reaches the rest.
        // Running steps are longer than the legs span (there is a flight phase), so the swing is capped at 40 degrees each way
        // about its middle (the hip flexes 120; this keeps a run's thigh well inside that, an assumption).
        a = MathF.Min(a, MaxSwing);
        float shift = MathF.Max(0f, a - HipExtension);
        float reach = 0f;

        for (int s = 0; s < 2; s++)
        {
            float legPhi = phi + s * MathF.PI;                    // the right leg a half stride behind the left
            float thigh = a * MathF.Sin(legPhi) + shift;          // forward is positive
            reach = MathF.Max(reach, MathF.Cos(thigh));           // the hips stand on the leg that reaches lowest
            float swing = MathF.Max(0f, MathF.Cos(legPhi));       // moving forward: the swing
            float bend = stanceKnee + (knee - stanceKnee) * swing * swing;
            var thighId = s == 0 ? PartId.ThighL : PartId.ThighR;
            var shankId = s == 0 ? PartId.ShankL : PartId.ShankR;
            var armId = s == 0 ? PartId.UpperArmL : PartId.UpperArmR;
            var foreId = s == 0 ? PartId.ForearmL : PartId.ForearmR;
            p.Joint[(int)thighId] = About(x, -thigh);             // a hanging bone swings forward with a turn about -X
            p.Joint[(int)shankId] = About(x, bend);               // the knee bends the other way
            float arm = -0.5f * (thigh - shift) * 1f;            // against its own leg
            p.Joint[(int)armId] = About(x, -arm);
            p.Joint[(int)foreId] = About(x, -elbow);
        }
        p.HipsLift = leg * (reach - 1f);
        return p;
    }

    /// <summary>
    /// Puts the parts of a body in the world from a pose: the person's feet at <paramref name="feet"/> facing
    /// <paramref name="yaw"/> (radians clockwise from north). Each part's position is its shape's middle, its orientation the
    /// turn of every joint up its chain. Done parent first, in <see cref="PartId"/> order, which is already parents before
    /// children.
    /// </summary>
    public static void Place(PartPlan[] plan, Vector3 feet, float yaw, BodyPose pose, Span<Vector3> positions, Span<Quaternion> orientations)
    {
        var heading = Quaternion.CreateFromAxisAngle(Vector3.UnitY, yaw);
        var lift = new Vector3(0f, pose.HipsLift, 0f);
        for (int i = 0; i < plan.Length; i++)
        {
            ref readonly var part = ref plan[i];
            if (part.Parent is null)
            {
                orientations[i] = heading * pose.Joint[i];
                positions[i] = feet + lift + Vector3.Transform(part.Centre, heading);
                continue;
            }
            int parent = (int)part.Parent.Value;
            var parentPart = plan[parent];
            // The joint is a point of the parent, standing; the part hangs from it, turned.
            var joint = positions[parent] + Vector3.Transform(part.JointAt - parentPart.Centre, orientations[parent]);
            orientations[i] = orientations[parent] * pose.Joint[i];
            positions[i] = joint + Vector3.Transform(part.Centre - part.JointAt, orientations[i]);
        }
    }
}
