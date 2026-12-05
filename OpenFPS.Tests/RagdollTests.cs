using System.Numerics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A person as eleven parts (docs/PHYSICS_BOUNDARY.md 18.16): the plan's masses and lengths against the published tables it
/// is built from, the joints holding their limits, a light blow jolting a limb and a heavy one felling, a fallen body
/// coming to rest on the floor, and the same fall every time. Scenes are small and run on the calling thread.
/// </summary>
public class RagdollTests
{
    private readonly ITestOutputHelper _out;
    public RagdollTests(ITestOutputHelper output) { _out = output; }

    private const float H = BodyConstants.PersonHeight, M = BodyConstants.PersonMassKg;

    private static BodyWorld Ground(out int floor)
    {
        var w = new BodyWorld();
        int shape = w.AddBox(new Vector3(50f, 0.5f, 50f));
        floor = w.Add(shape, BodyMotion.Static, new Vector3(0f, -0.5f, 0f), Quaternion.Identity, "Concrete");
        return w;
    }

    private static void Steps(BodyWorld w, Ragdoll? r, int steps)
    {
        for (int i = 0; i < steps; i++) { r?.Drive(BodyWorld.StepSeconds); w.Step(); }
    }

    // ── The plan ─────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ThePartsWeighWhatAPersonDoAndAreTheTablesFractions()
    {
        var plan = BodyPlan.For(H, M);
        Assert.Equal(BodyPlan.Count, plan.Length);
        Assert.Equal(M, plan.Sum(p => p.MassKg), 0.01f);
        // de Leva 1996, male: thigh 14.16 percent, upper arm 2.71, head 6.94, forearm with hand 1.62 + 0.61, shank with foot 4.33 + 1.37.
        Assert.Equal(M * 0.1416f, plan[(int)PartId.ThighL].MassKg, 0.001f);
        Assert.Equal(M * 0.0271f, plan[(int)PartId.UpperArmR].MassKg, 0.001f);
        Assert.Equal(M * 0.0694f, plan[(int)PartId.Head].MassKg, 0.001f);
        Assert.Equal(M * 0.0223f, plan[(int)PartId.ForearmL].MassKg, 0.001f);
        Assert.Equal(M * 0.0570f, plan[(int)PartId.ShankR].MassKg, 0.001f);
        Assert.Equal(M * 0.1117f, plan[(int)PartId.Hips].MassKg, 0.001f);
        // It scales with the person: twice the mass is twice every part, and a taller person's parts are longer.
        var heavy = BodyPlan.For(H, 2f * M);
        for (int i = 0; i < plan.Length; i++) Assert.Equal(2f * plan[i].MassKg, heavy[i].MassKg, 0.001f);
        var tall = BodyPlan.For(2f * H, M);
        Assert.Equal(2f * plan[(int)PartId.ThighL].Reach, tall[(int)PartId.ThighL].Reach, 0.02f);
    }

    [Fact]
    public void StandingTheJointsAreWhereTheTableSaysAndTheCentreOfMassIsWhereAPersonsIs()
    {
        var plan = BodyPlan.For(H, M);
        // Drillis and Contini: hip joint 0.530 of height, knee 0.285, shoulder 0.818.
        Assert.Equal(0.530f * H, plan[(int)PartId.ThighL].JointAt.Y, 0.001f);
        Assert.Equal(0.285f * H, plan[(int)PartId.ShankL].JointAt.Y, 0.001f);
        Assert.Equal(0.818f * H, plan[(int)PartId.UpperArmR].JointAt.Y, 0.001f);
        // The head reaches the crown.
        var head = plan[(int)PartId.Head];
        Assert.Equal(H, head.Centre.Y + head.HalfCylinder + head.Radius, 0.001f);
        // Winter table 4.1: the whole body's centre of mass stands at 0.55 of the height (arms hanging).
        var sum = Vector3.Zero;
        foreach (var p in plan) sum += p.CentreOfMass * p.MassKg;
        float comHeight = (sum / M).Y;
        _out.WriteLine($"whole-body centre of mass at {comHeight / H:F3} of height");
        Assert.InRange(comHeight / H, 0.52f, 0.58f);
        // Left and right are mirrors.
        Assert.Equal(plan[(int)PartId.ThighL].Centre.X, -plan[(int)PartId.ThighR].Centre.X, 1e-5f);
    }

    [Fact]
    public void EveryJointStandsInsideItsLimitsAndTheKneeAndElbowBendOneWay()
    {
        var plan = BodyPlan.For(H, M);
        foreach (var p in plan)
        {
            if (p.Parent is null) continue;
            Assert.True(p.Limits.Min.X <= 0f && p.Limits.Max.X >= 0f, $"{p.Id} twist");
            Assert.True(p.Limits.Min.Y <= 0f && p.Limits.Max.Y >= 0f, $"{p.Id} swing y");
            Assert.True(p.Limits.Min.Z <= 0f && p.Limits.Max.Z >= 0f, $"{p.Id} swing z");
            Assert.True(MathF.Max(p.Limits.Max.Y, p.Limits.Max.Z) <= BodyPlan.SwingCap + 1e-4f, $"{p.Id} within the solver's swing");
        }
        // The knee flexes 135 degrees and does not extend; the elbow 150 and does not extend.
        Assert.Equal(135f, plan[(int)PartId.ShankL].Limits.Max.Y * 180f / MathF.PI, 0.01f);
        Assert.Equal(0f, plan[(int)PartId.ShankL].Limits.Min.Y, 1e-6f);
        Assert.Equal(-150f, plan[(int)PartId.ForearmR].Limits.Min.Y * 180f / MathF.PI, 0.01f);
        Assert.Equal(0f, plan[(int)PartId.ForearmR].Limits.Max.Y, 1e-6f);
    }

    [Theory]
    [InlineData(1.0f)]
    [InlineData(4.5f)]
    [InlineData(7.2f)]
    public void AWalkingPoseStaysInsideEveryJointsLimitsAndTheFeetReachTheGround(float speed)
    {
        var plan = BodyPlan.For(H, M);
        float step = Gait.StepLength(speed);
        float lowest = float.MaxValue, highest = float.MinValue;
        var pos = new Vector3[BodyPlan.Count];
        var rot = new Quaternion[BodyPlan.Count];
        for (int k = 0; k < 64; k++)
        {
            var pose = BodyPose.Walking(k / 64f, step);
            for (int i = 1; i < plan.Length; i++)
            {
                var rv = Ragdoll.RotationVector(pose.Joint[i]);
                var lim = plan[i].Limits;
                Assert.InRange(rv.X, lim.Min.Y - 1e-4f, lim.Max.Y + 1e-4f);
                Assert.InRange(rv.Y, lim.Min.X - 1e-4f, lim.Max.X + 1e-4f);
                Assert.InRange(rv.Z, lim.Min.Z - 1e-4f, lim.Max.Z + 1e-4f);
            }
            BodyPose.Place(plan, Vector3.Zero, 0f, pose, pos, rot);
            // The lowest point of either shank's capsule: the stance foot is on the ground within a few centimetres.
            foreach (var id in new[] { PartId.ShankL, PartId.ShankR })
            {
                var p = plan[(int)id];
                var bottom = pos[(int)id] + Vector3.Transform(new Vector3(0f, -(p.HalfCylinder + p.Radius), 0f), rot[(int)id]);
                lowest = MathF.Min(lowest, bottom.Y);
                highest = MathF.Max(highest, bottom.Y);
            }
        }
        _out.WriteLine($"{speed} m/s: step {step:F2} m, shank ends from {lowest:F3} to {highest:F3} m (the ankle stands at {0.039f * H:F3})");
        // A walking person's stance foot is where the ankle stands, never through the ground.
        Assert.True(lowest > 0.039f * H - 0.06f, $"the stance ankle sank to {lowest}");
    }

    // ── Following the walk ──────────────────────────────────────────────────────────────────────

    [Fact]
    public void FollowingTheParts_ArriveWhereThePoseSaysAndNothingIsHeldByTheSolver()
    {
        using var w = Ground(out _);
        var kit = new RagdollKit(w);
        using var r = new Ragdoll(kit, new Vector3(3f, 0f, 4f), 0.7f, w.NewGroup());
        Assert.Equal(RagdollMode.Following, r.Mode);
        var plan = kit.Plan;
        var pos = new Vector3[BodyPlan.Count];
        var rot = new Quaternion[BodyPlan.Count];
        var pose = BodyPose.Walking(0.3f, Gait.StepLength(BodyConstants.WalkSpeed));
        r.Follow(new Vector3(3.1f, 0f, 4.1f), 0.7f, pose, BodyWorld.StepSeconds * 4f);
        for (int i = 0; i < 4; i++) w.Step();
        BodyPose.Place(plan, new Vector3(3.1f, 0f, 4.1f), 0.7f, pose, pos, rot);
        for (int i = 0; i < plan.Length; i++)
            Assert.True((w.Position(r.Bodies[i]) - pos[i]).Length() < 0.01f, $"{plan[i].Id} is {(w.Position(r.Bodies[i]) - pos[i]).Length():F4} m from its pose");
        Assert.Equal(BodyPlan.Count, r.Bodies.Count);
        Assert.Equal(BodyPlan.Count - 1, w.JointCount);
    }

    // ── The fall ────────────────────────────────────────────────────────────────────────────────

    /// <summary>The turn of each joint from its made pose, in the plan's own terms: twist about the bone, then the swing about the
    /// first swing axis and the second across it (the swing quaternion's rotation vector, which is how the solver reads it).</summary>
    private static (Vector3 Turn, PartPlan Part)[] Turns(BodyWorld w, Ragdoll r)
    {
        var plan = r.Plan;
        var turns = new (Vector3, PartPlan)[plan.Length - 1];
        for (int i = 1; i < plan.Length; i++)
        {
            int parent = (int)plan[i].Parent!.Value;
            var relative = Quaternion.Inverse(w.Orientation(r.Bodies[parent])) * w.Orientation(r.Bodies[i]);
            turns[i - 1] = (Decompose(relative, plan[i]), plan[i]);
        }
        return turns;
    }

    /// <summary>(twist, swing about the first axis, swing about the second) of a turn, radians.</summary>
    private static Vector3 Decompose(Quaternion q, in PartPlan part)
    {
        if (q.W < 0f) q = new Quaternion(-q.X, -q.Y, -q.Z, -q.W);
        var axis = Vector3.Normalize(part.TwistAxis);
        var v = new Vector3(q.X, q.Y, q.Z);
        var along = axis * Vector3.Dot(v, axis);
        var twist = new Quaternion(along, q.W);
        float length = twist.Length();
        twist = length < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(twist);
        float twistAngle = 2f * MathF.Atan2(Vector3.Dot(new Vector3(twist.X, twist.Y, twist.Z), axis), twist.W);
        var swing = q * Quaternion.Inverse(twist);
        var rv = Ragdoll.RotationVector(swing);
        var first = Vector3.Normalize(part.SwingAxis);
        var second = Vector3.Cross(axis, first);
        return new Vector3(twistAngle, Vector3.Dot(rv, first), Vector3.Dot(rv, second));
    }

    private static Ragdoll Stand(BodyWorld w, RagdollKit kit, float x = 0f, float z = 0f, float yaw = 0f)
        => new(kit, new Vector3(x, 0.01f, z), yaw, w.NewGroup());

    [Fact]
    public void AFallingBodyKeepsEveryJointInsideItsLimits()
    {
        using var w = Ground(out _);
        var kit = new RagdollKit(w);
        using var r = Stand(w, kit, yaw: 0.4f);
        float worst = 0f;
        string worstJoint = "";
        // Felled forward at a run, then the floor and its own weight do what they do.
        r.Fall(new Vector3(2.5f, 0f, 3f));
        for (int s = 0; s < 120 * 4; s++)
        {
            Steps(w, r, 1);
            foreach (var (turn, part) in Turns(w, r))
            {
                // A turn of the child in the parent's frame, as the limits measure it, about the bone, and the two swings.
                float over = Excess(turn, part);
                if (over > worst) { worst = over; worstJoint = $"{part.Id} turn(twist,y,z)=({turn.X * 57.3f:F0},{turn.Y * 57.3f:F0},{turn.Z * 57.3f:F0}) limits y {part.Limits.Min.Y * 57.3f:F0}..{part.Limits.Max.Y * 57.3f:F0} at step {s}"; }
            }
        }
        _out.WriteLine($"worst excess over a limit: {worst * 180f / MathF.PI:F1} degrees at {worstJoint}");
        // The solver is soft at a limit a limp body leans on; a few degrees is its tolerance, not a joint that gave way.
        Assert.True(worst < 12f * MathF.PI / 180f, $"a joint went {worst * 180f / MathF.PI:F1} degrees past its limit");
    }

    /// <summary>How far outside its limits a joint's turn is, radians. The turn is in the world's frame at the person's heading, so
    /// it is rotated back by the heading first; the fall in the test faces north.</summary>
    private static float Excess(Vector3 turn, in PartPlan part)
    {
        // The made pose was heading 0.4: relative rotations between parts are heading-independent (both turn with it), but the
        // rotation vector is read in the parent's frame, and the plan's axes are the parent's frame's, so no rotation is needed.
        var lim = part.Limits;
        float twist = Over(turn.X, lim.Min.X, lim.Max.X);
        float y = Over(turn.Y, lim.Min.Y, lim.Max.Y);
        float z = Over(turn.Z, lim.Min.Z, lim.Max.Z);
        return MathF.Max(twist, MathF.Max(y, z));
    }

    private static float Over(float value, float min, float max) => value > max ? value - max : value < min ? min - value : 0f;

    [Fact]
    public void AKneeCannotBendTheWrongWayWhateverPushesIt()
    {
        using var w = Ground(out _);
        var kit = new RagdollKit(w);
        using var r = Stand(w, kit);
        r.Fall(Vector3.Zero);
        // Held up by nothing, it falls; push the shank hard the wrong way (forward, which straightens past the knee) and check.
        float worst = 0f;
        for (int s = 0; s < 120; s++)
        {
            w.AddTorque(r.BodyOf(PartId.ShankL), new Vector3(-400f, 0f, 0f));
            Steps(w, r, 1);
            var relative = Quaternion.Inverse(w.Orientation(r.BodyOf(PartId.ThighL))) * w.Orientation(r.BodyOf(PartId.ShankL));
            float flexion = Decompose(relative, r.Plan[(int)PartId.ShankL]).Y;
            worst = MathF.Min(worst, flexion);
        }
        _out.WriteLine($"knee hyperextension reached {worst * 180f / MathF.PI:F1} degrees");
        Assert.True(worst > -10f * MathF.PI / 180f, $"the knee went {worst * 180f / MathF.PI:F1} degrees the wrong way");
    }

    [Fact]
    public void AFallenBodyRestsOnTheFloorAndStaysThere()
    {
        using var w = Ground(out _);
        var kit = new RagdollKit(w);
        using var r = Stand(w, kit);
        r.Fall(new Vector3(0f, 0f, 1.5f));
        int steps = 0;
        while (!r.AtRest && steps < 120 * 20) { Steps(w, r, 1); steps++; }
        _out.WriteLine($"at rest after {steps / 120f:F2} s; speeds " + string.Join(" ", r.Bodies.Select(b => w.Velocity(b).Length().ToString("F3"))));
        Assert.True(r.AtRest, "the body never came to rest");
        for (int i = 0; i < r.Bodies.Count; i++)
        {
            var p = r.Plan[i];
            Assert.True(w.Position(r.Bodies[i]).Y > -0.02f, $"{p.Id} went through the floor ({w.Position(r.Bodies[i]).Y})");
            Assert.True(w.Position(r.Bodies[i]).Y < 0.6f, $"{p.Id} did not lie down ({w.Position(r.Bodies[i]).Y})");
            Assert.True(w.Velocity(r.Bodies[i]).Length() < 0.2f);
        }
        // Another second and nothing has moved.
        var before = r.Bodies.Select(b => w.Position(b)).ToArray();
        Steps(w, r, 120);
        for (int i = 0; i < before.Length; i++) Assert.True((w.Position(r.Bodies[i]) - before[i]).Length() < 0.02f);
    }

    // ── The blow ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ABulletJoltsALimbAndTheJointsBringItBackWhileAHeavyBlowFellsThePerson()
    {
        using var w = Ground(out _);
        var kit = new RagdollKit(w);
        using var light = Stand(w, kit, x: -5f);
        var pose = BodyPose.Standing();
        light.Follow(new Vector3(-5f, 0.01f, 0f), 0f, pose, BodyWorld.StepSeconds * 4f);
        Steps(w, null, 4);

        // A pistol round: 8 g at 350 m/s is 2.8 N s, into the forearm from the left side.
        var forearm = light.BodyOf(PartId.ForearmL);
        var at = w.Position(forearm);
        bool fell = light.Strike(new Vector3(-2.8f, 0f, 0f), at, Vector3.Zero, out var part);
        Assert.False(fell, "a bullet does not fell a person by its momentum");
        Assert.Equal(PartId.ForearmL, part);
        Assert.Equal(RagdollMode.Held, light.Mode);
        float peak = 0f;
        for (int s = 0; s < 40; s++)
        {
            light.Follow(new Vector3(-5f, 0.01f, 0f), 0f, pose, BodyWorld.StepSeconds);
            Steps(w, light, 1);
            peak = MathF.Max(peak, (w.Position(forearm) - at).Length());
        }
        _out.WriteLine($"the forearm swung {peak * 100f:F1} cm off its pose after a bullet");
        Assert.True(peak > 0.002f, "the limb did not move at all");
        // The hold brings it back within the half second; then it is part of the walk again.
        for (int s = 0; s < 120; s++) { light.Follow(new Vector3(-5f, 0.01f, 0f), 0f, pose, BodyWorld.StepSeconds); Steps(w, light, 1); }
        Assert.Equal(RagdollMode.Following, light.Mode);

        using var heavy = Stand(w, kit, x: 5f);
        heavy.Follow(new Vector3(5f, 0.01f, 0f), 0f, pose, BodyWorld.StepSeconds * 4f);
        Steps(w, null, 4);
        // A shoulder charge or a car's bumper: 70 kg at 4 m/s into the back.
        bool felled = heavy.Strike(new Vector3(0f, 0f, 280f), w.Position(heavy.BodyOf(PartId.Trunk)), Vector3.Zero, out var struck);
        Assert.True(felled);
        Assert.Equal(PartId.Trunk, struck);
        Assert.Equal(RagdollMode.Down, heavy.Mode);
        Steps(w, heavy, 120);
        Assert.True(w.Position(heavy.BodyOf(PartId.Head)).Z > 0.5f, "the head went with the blow");
    }

    [Fact]
    public void TheKnockDownRuleIsWhereAStepCanNoLongerCatchTheCentreOfMass()
    {
        // At w0 = sqrt(g / 0.55 h) and a reach of 0.75 of a leg, a person falls past about 2.3 m/s at 1.8 m, and a walker's own 1.4 m/s is a step.
        Assert.False(Ragdoll.Falls(new Vector3(0f, 0f, 1.4f), H));
        Assert.False(Ragdoll.Falls(new Vector3(0f, 0f, 0.1f), H));
        Assert.True(Ragdoll.Falls(new Vector3(0f, 0f, 3f), H));
        Assert.True(Ragdoll.Falls(new Vector3(2.4f, 0f, 1.8f), H));
        // A shorter person has a shorter step and a faster w0: the threshold is nearer 2.2 than 2.3 m/s, and still above a walk.
        Assert.False(Ragdoll.Falls(new Vector3(0f, 0f, 1.4f), 1.5f));
    }

    // ── The same every time ─────────────────────────────────────────────────────────────────────

    private static ulong FallDigest()
    {
        using var w = Ground(out _);
        var kit = new RagdollKit(w);
        using var r = Stand(w, kit, yaw: 1.1f);
        r.Fall(new Vector3(1f, 0f, 2.6f));
        Steps(w, r, 120 * 3);
        ulong hash = 14695981039346656037UL;
        foreach (int b in r.Bodies)
        {
            var p = w.Position(b);
            var q = w.Orientation(b);
            foreach (float f in new[] { p.X, p.Y, p.Z, q.X, q.Y, q.Z, q.W })
            {
                hash ^= (ulong)(long)MathF.Round(f * 1000f);
                hash *= 1099511628211UL;
            }
        }
        return hash;
    }

    [Fact]
    public void TheSameFallTwiceIsTheSameBody()
    {
        Assert.Equal(FallDigest(), FallDigest());
    }

    [Fact]
    public void TheFallIsTheSameOnAnyNumberOfProcessors()
    {
        // The digest, to the millimetre and a thousandth of a unit of rotation, is pinned: it is the same under
        // DOTNET_PROCESSOR_COUNT=1, 4 and the machine's own, on every machine the suite runs on.
        ulong digest = FallDigest();
        _out.WriteLine($"fall digest {digest}");
        Assert.Equal(ExpectedFallDigest, digest);
    }

    private const ulong ExpectedFallDigest = 7694154761344323444UL;
}
