using System.Numerics;

namespace OpenFPS.Physics;

/// <summary>The eleven parts of a person (docs/PHYSICS_BOUNDARY.md 18.16).</summary>
public enum PartId : byte
{
    Hips, Trunk, Head,
    UpperArmL, UpperArmR, ForearmL, ForearmR,
    ThighL, ThighR, ShankL, ShankR,
}

/// <summary>
/// One part of a person standing: its mass, shape, where it is and where it joins the part above it. Frame: origin on the
/// ground under the feet, +Y up, +Z forward, +X the person's left. Every part is made upright (capsules along Y), so a
/// standing person's parts all have the identity rotation.
/// </summary>
/// <param name="Centre">The middle of the shape, standing.</param>
/// <param name="ComOffset">Where the centre of mass is from the middle of the shape.</param>
/// <param name="JointAt">Where it joins its parent, standing.</param>
/// <param name="TwistAxis">The bone's direction from the joint, the axis of the twist.</param>
/// <param name="SwingAxis">The axis of the first swing (the second is across both); with the limbs' twist axis pointing
/// down, a negative turn about it is flexion at the hip, shoulder and elbow and a positive turn is flexion at the knee.</param>
public readonly record struct PartPlan(
    PartId Id, PartId? Parent, float MassKg, bool IsBox, Vector3 BoxHalf, float Radius, float HalfCylinder,
    Vector3 Centre, Vector3 ComOffset, Vector3 JointAt, Vector3 TwistAxis, Vector3 SwingAxis,
    BodyWorld.JointLimits Limits)
{
    /// <summary>The centre of mass, standing.</summary>
    public Vector3 CentreOfMass => Centre + ComOffset;

    /// <summary>The farthest the part reaches from its centre, metres.</summary>
    public float Reach => IsBox ? BoxHalf.Length() : HalfCylinder + Radius;
}

/// <summary>
/// The body plan: the eleven parts a person is, scaled from a height and a mass (docs/PHYSICS_BOUNDARY.md 18.16). Nothing
/// here is tuned by ear; every number is a published fraction or a derivation from one:
/// <list type="bullet">
/// <item>Mass of each part: de Leva, J Biomech 29(9):1223-1230 (1996), the adjusted Zatsiorsky-Seluyanov table for males
/// as a percentage of body mass: head 6.94, upper trunk 15.96 and middle trunk 16.33 (the trunk), lower trunk 11.17
/// (the hips), upper arm 2.71, forearm 1.62, hand 0.61, thigh 14.16, shank 4.33, foot 1.37. They sum to 100. A forearm
/// is joined to its hand and a shank to its foot, so the eleven parts keep the whole.</item>
/// <item>Lengths as fractions of height: Drillis and Contini (1966) as tabulated in Winter, Biomechanics and Motor Control
/// of Human Movement, 4th ed. (2009), figure 4.1: shoulder height 0.818, hip joint 0.530, knee 0.285, ankle 0.039, upper
/// arm 0.186, forearm 0.146, hand 0.108, thigh 0.245, shank 0.246, foot length 0.152, shoulder width 0.259, hip width
/// 0.191, head from chin to crown 0.130.</item>
/// <item>Centre of mass along each bone from its proximal end: Dempster (1955) as tabulated in Winter table 4.1: upper arm
/// 0.436, forearm 0.430, hand 0.506, thigh 0.433, shank 0.433, foot 0.5 of its length, head 0.5, trunk 0.5. A forearm and
/// hand together, and a shank and foot, are combined by their masses.</item>
/// <item>Density of each part, Dempster (1955) in Winter table 4.1 (g/cm3): hand 1.16, forearm 1.13, upper arm 1.07, foot
/// 1.10, leg 1.09, thigh 1.05, head and neck 1.11, trunk 1.03. A capsule's radius is the one that holds the part's mass at its
/// density over its length; a box's depth is the one that does.</item>
/// <item>Limits on each joint: the ranges of motion of the American Academy of Orthopaedic Surgeons (Greene and Heckman,
/// The Clinical Measurement of Joint Motion, 1994) and Norkin and White (Measurement of Joint Motion, 4th ed. 2009), taken
/// at the end that is smaller where they differ. Twist is taken symmetric at the smaller of the two rotations. The solver
/// cannot hold a swing of a half turn, so the shoulder's flexion and abduction stop at 170 degrees.</item>
/// </list>
/// Two things are not measured and are assumptions: each joint's tolerance across its hinge (3 degrees at the knee and
/// elbow, which swing one way only), and the strength of each joint (<see cref="JointStrength"/>).
/// </summary>
public static class BodyPlan
{
    public const int Count = 11;

    private const float Deg = MathF.PI / 180f;

    /// <summary>How strong a joint's muscles are, as a multiple of the part's own weight held out at its centre of mass: an
    /// assumption (a leg can hold itself out level, a person lifts more than their own limb), not a measured figure; it
    /// decides how large a blow is held and how large one makes a limb give.</summary>
    public const float JointStrength = 3f;

    /// <summary>How far a swing can be at most, radians: the solver's decomposition does not hold a half turn.</summary>
    public const float SwingCap = 170f * Deg;

    // de Leva male, percent of body mass.
    private const float HeadPct = 6.94f, TrunkPct = 15.96f + 16.33f, HipsPct = 11.17f;
    private const float UpperArmPct = 2.71f, ForearmPct = 1.62f, HandPct = 0.61f;
    private const float ThighPct = 14.16f, ShankPct = 4.33f, FootPct = 1.37f;

    // Dempster, g/cm3 (Winter 4.1).
    private const float GccHand = 1.16f, GccForearm = 1.13f, GccUpperArm = 1.07f, GccFoot = 1.10f,
                        GccLeg = 1.09f, GccThigh = 1.05f, GccHead = 1.11f, GccTrunk = 1.03f;

    /// <summary>The plan for a person of this height and mass, in <see cref="PartId"/> order.</summary>
    public static PartPlan[] For(float heightMetres, float massKg)
    {
        float h = heightMetres;
        float m = massKg;
        float M(float pct) => m * pct / 100f;

        // Heights of the joints and the lengths between them.
        float shoulderY = 0.818f * h, hipY = 0.530f * h, kneeY = 0.285f * h, ankleY = 0.039f * h;
        float elbowY = shoulderY - 0.186f * h;
        float headLen = 0.130f * h;
        float headBaseY = h - headLen;
        float shoulderHalf = 0.259f * h / 2f, hipHalf = 0.191f * h / 2f;

        var plan = new PartPlan[Count];

        // Limbs: a capsule from the joint to the next joint, of the mass the table gives it.
        float RadiusOf(float massPart, float density, float length) => MathF.Sqrt(massPart / (density * 1000f * MathF.PI * length));

        // Upper arm.
        float uaLen = 0.186f * h, uaM = M(UpperArmPct);
        float uaR = RadiusOf(uaM, GccUpperArm, uaLen);
        // Forearm and hand: the capsule spans the forearm; the hand's mass and centre are folded in.
        float faLen = 0.146f * h, handLen = 0.108f * h;
        float faM = M(ForearmPct), handM = M(HandPct), faHandM = faM + handM;
        float faHandCom = (faM * 0.430f * faLen + handM * (faLen + 0.506f * handLen)) / faHandM;   // from the elbow
        float faDensity = (faM * GccForearm + handM * GccHand) / faHandM;
        float faR = RadiusOf(faHandM, faDensity, faLen);
        // Thigh.
        float thLen = 0.245f * h, thM = M(ThighPct);
        float thR = RadiusOf(thM, GccThigh, thLen);
        // Shank and foot: the capsule spans the shank; the foot's mass is folded in at its own middle, forward of the ankle
        // by half its length less the ankle's place in it (the ankle is about 0.2 of the foot's length from the heel).
        float shLen = 0.246f * h, footLen = 0.152f * h;
        float shM = M(ShankPct), footM = M(FootPct), shFootM = shM + footM;
        float footForward = (0.5f - 0.2f) * footLen;
        float footDown = ankleY / 2f;                                 // the foot's middle, below the ankle joint (ankle is at ankleY)
        float shDensity = (shM * GccLeg + footM * GccFoot) / shFootM;
        float shR = RadiusOf(shFootM, shDensity, shLen);

        Vector3 down = new(0f, -1f, 0f), up = new(0f, 1f, 0f), side = new(1f, 0f, 0f);

        // The shoulder and hip joints sit a joint radius inside the limb: an arm hangs beside the trunk, a leg under the hip.
        float shoulderX = shoulderHalf, hipX = hipHalf;

        // Trunk and hips: boxes. Hips from the crotch to the top of the pelvis, the trunk from there to the shoulders.
        float hipsBottom = hipY - 0.050f * h, hipsTop = hipY + 0.050f * h;
        float hipsM = M(HipsPct), trunkM = M(TrunkPct);
        float hipsH = hipsTop - hipsBottom, hipsW = hipHalf * 2f;
        float hipsD = hipsM / (GccTrunk * 1000f * hipsW * hipsH);
        float trunkH = shoulderY - hipsTop, trunkW = BodyConstants.TorsoWidth * h / BodyConstants.PersonHeight;
        float trunkD = trunkM / (GccTrunk * 1000f * trunkW * trunkH);

        // The head: a capsule over the crown to chin; the neck is the span between the shoulders and its base, carried by the
        // trunk (the head's joint is at its base).
        float headM = M(HeadPct);
        float headR = RadiusOf(headM, GccHead, headLen);

        BodyWorld.JointLimits Lim(float yMin, float yMax, float zMin, float zMax, float twist)
            => new(new Vector3(-twist, yMin, zMin), new Vector3(twist, yMax, zMax));

        // Hips: the root; no joint.
        plan[(int)PartId.Hips] = new PartPlan(PartId.Hips, null, hipsM, true, new Vector3(hipsW / 2f, hipsH / 2f, hipsD / 2f), 0f, 0f,
            new Vector3(0f, (hipsBottom + hipsTop) / 2f, 0f), Vector3.Zero, new Vector3(0f, hipY, 0f), up, side, default);

        // Trunk (lumbar and thoracic joint at the top of the pelvis): flexion 80, extension 25, lateral 35, rotation 45.
        plan[(int)PartId.Trunk] = new PartPlan(PartId.Trunk, PartId.Hips, trunkM, true, new Vector3(trunkW / 2f, trunkH / 2f, trunkD / 2f), 0f, 0f,
            new Vector3(0f, hipsTop + trunkH / 2f, 0f), Vector3.Zero, new Vector3(0f, hipsTop, 0f), up, side,
            Lim(-25f * Deg, 80f * Deg, -35f * Deg, 35f * Deg, 45f * Deg));

        // Head (cervical): flexion 45, extension 45, lateral 45, rotation 60 each way.
        float headHalfCyl = MathF.Max(0.001f, headLen / 2f - headR);
        plan[(int)PartId.Head] = new PartPlan(PartId.Head, PartId.Trunk, headM, false, default, headR, headHalfCyl,
            new Vector3(0f, headBaseY + headLen / 2f, 0f), Vector3.Zero,
            new Vector3(0f, headBaseY, 0f), up, side, Lim(-45f * Deg, 45f * Deg, -45f * Deg, 45f * Deg, 60f * Deg));

        for (int s = 0; s < 2; s++)
        {
            int sign = s == 0 ? 1 : -1;               // +X is the left
            float sx = sign * shoulderX, hx = sign * hipX;
            var armPart = s == 0 ? PartId.UpperArmL : PartId.UpperArmR;
            var foreId = s == 0 ? PartId.ForearmL : PartId.ForearmR;
            var thighId = s == 0 ? PartId.ThighL : PartId.ThighR;
            var shankId = s == 0 ? PartId.ShankL : PartId.ShankR;

            // Shoulder: flexion 180 (capped), extension 60, abduction 180 (capped), adduction 50, internal rotation 70, external 90.
            // A turn about +Z carries a hanging bone toward +X, so the left arm's abduction is positive and the right's negative.
            float abd = SwingCap, add = 50f * Deg;
            plan[(int)armPart] = new PartPlan(armPart, PartId.Trunk, uaM, false, default, uaR, MathF.Max(0.001f, uaLen / 2f - uaR),
                new Vector3(sx, shoulderY - uaLen / 2f, 0f), new Vector3(0f, (uaLen / 2f) - 0.436f * uaLen, 0f),
                new Vector3(sx, shoulderY, 0f), down, side,
                new BodyWorld.JointLimits(new Vector3(-70f * Deg, -SwingCap, sign > 0 ? -add : -abd), new Vector3(70f * Deg, 60f * Deg, sign > 0 ? abd : add)));

            // Elbow: flexion 150, extension 0; forearm turns 80 each way (pronation and supination).
            plan[(int)foreId] = new PartPlan(foreId, armPart, faHandM, false, default, faR, MathF.Max(0.001f, faLen / 2f - faR),
                new Vector3(sx, elbowY - faLen / 2f, 0f), new Vector3(0f, (faLen / 2f) - faHandCom, 0f),
                new Vector3(sx, elbowY, 0f), down, side,
                new BodyWorld.JointLimits(new Vector3(-80f * Deg, -150f * Deg, -3f * Deg), new Vector3(80f * Deg, 0f, 3f * Deg)));

            // Hip: flexion 120, extension 20, abduction 45, adduction 30, rotation 45 each way.
            float hAbd = 45f * Deg, hAdd = 30f * Deg;
            plan[(int)thighId] = new PartPlan(thighId, PartId.Hips, thM, false, default, thR, MathF.Max(0.001f, thLen / 2f - thR),
                new Vector3(hx, hipY - thLen / 2f, 0f), new Vector3(0f, (thLen / 2f) - 0.433f * thLen, 0f),
                new Vector3(hx, hipY, 0f), down, side,
                new BodyWorld.JointLimits(new Vector3(-45f * Deg, -120f * Deg, sign > 0 ? -hAdd : -hAbd), new Vector3(45f * Deg, 20f * Deg, sign > 0 ? hAbd : hAdd)));

            // Knee: flexion 135, extension 0; a turn of 10 degrees each way.
            float shCom = 0.433f * shLen;                         // the shank's, from the knee
            float comDown = (shM * shCom + footM * (shLen + footDown)) / shFootM;
            float comFwd = footM * footForward / shFootM;
            // The capsule runs from the knee to the sole (the shank and the foot's depth below the ankle), so a person stands on
            // their feet and not on a point seven centimetres above the floor; the centre of mass stays where the two parts put it.
            float shDeep = shLen + ankleY;
            plan[(int)shankId] = new PartPlan(shankId, thighId, shFootM, false, default, shR, MathF.Max(0.001f, shDeep / 2f - shR),
                new Vector3(hx, kneeY - shDeep / 2f, 0f), new Vector3(0f, (shDeep / 2f) - comDown, comFwd),
                new Vector3(hx, kneeY, 0f), down, side,
                new BodyWorld.JointLimits(new Vector3(-10f * Deg, 0f, -3f * Deg), new Vector3(10f * Deg, 135f * Deg, 3f * Deg)));
        }

        return plan;
    }

    /// <summary>The farthest a step reaches, metres: about three quarters of a leg (hip joint to the ground), by assumption
    /// (the extrapolated centre of mass of Hof, Gazendam and Sinke, J Biomech 38:1-8 (2005), is recovered by a step to
    /// where it falls; a step is a leg's reach less what the leg must still hold).</summary>
    public static float StepReach(float heightMetres) => 0.75f * 0.530f * heightMetres;

    /// <summary>Strength of a part's joint, N m: <see cref="JointStrength"/> times its weight at its centre of mass's lever
    /// from the joint.</summary>
    public static float TorqueLimit(in PartPlan part)
        => JointStrength * part.MassKg * Earth.StandardGravity * MathF.Max(0.05f, (part.CentreOfMass - part.JointAt).Length());
}
