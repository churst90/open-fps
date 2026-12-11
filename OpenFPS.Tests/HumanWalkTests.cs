using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The drawn walk (docs/GRAPHICS.md, stage 7 step 2): BodyPose's one walk on the MakeHuman skeleton, the standing
/// skin where step 1 left it, the feet a step apart at a heel strike, and a walk whose heel comes down on the update
/// its step is heard.
/// </summary>
public class HumanWalkTests(ITestOutputHelper output)
{
    private static Human Fitted(float metres, bool male = true, float kilograms = 0f, float waist = 0f, float arm = 0f)
    {
        var person = new Population.Person(male, 35f, metres, kilograms > 0f ? kilograms : 24f * metres * metres,
                                           waist > 0f ? waist : 0.52f * metres, arm > 0f ? arm : 0.18f * metres);
        return Human.Fit(person).Body;
    }

    [Fact]
    public void Every_bone_rides_a_body_plan_part()
    {
        var parts = Human.BoneParts;
        Assert.Equal(Human.BoneCount, parts.Count);
        Assert.All(parts, p => Assert.InRange(p, 0, BodyPlan.Count - 1));
        // Every part the plan has is a part some bone rides.
        Assert.Equal(BodyPlan.Count, parts.Distinct().Count());
        // The order the table is written in is BodyPose's: Hips, Trunk, Head, arms, legs.
        Assert.Equal((int)PartId.Hips, parts[Array.FindIndex(Human.Data.Value.Bones, b => b.Name == "pelvis")]);
        Assert.Equal((int)PartId.Trunk, parts[Array.FindIndex(Human.Data.Value.Bones, b => b.Name == "spine_01")]);
        Assert.Equal((int)PartId.Head, parts[Array.FindIndex(Human.Data.Value.Bones, b => b.Name == "head")]);
        Assert.Equal((int)PartId.ThighL, parts[Array.FindIndex(Human.Data.Value.Bones, b => b.Name == "thigh_l")]);
        Assert.Equal((int)PartId.ShankR, parts[Array.FindIndex(Human.Data.Value.Bones, b => b.Name == "calf_r")]);
    }

    [Theory]
    [InlineData(1.60f)]
    [InlineData(1.90f)]
    public void The_standing_pose_leaves_the_skin_where_step_1_put_it(float metres)
    {
        var body = Fitted(metres);
        var bind = body.Standing();
        var parts = HumanWalk.Parts(BodyPose.Standing(), body.PartJoints());
        Assert.All(parts, m => Assert.True(IsIdentity(m), $"a standing part moved: {m}"));
        var bones = HumanWalk.Bones(parts, Human.BoneParts, Human.BoneCount);
        var skinned = body.Skinned(bind, bones);
        float moved = 0f;
        for (int v = 0; v < bind.Length; v++) moved = MathF.Max(moved, Vector3.Distance(bind[v], skinned[v]));
        output.WriteLine($"{body.Height:F3} m: the standing skin moved at most {moved * 1000f:F4} mm");
        Assert.InRange(moved, 0f, 1e-3f);
    }

    [Theory]
    [InlineData(1.60f)]
    [InlineData(1.90f)]
    public void Walking_at_quarter_phase_puts_the_left_foot_a_step_ahead(float metres)
    {
        var body = Fitted(metres);
        var d = Human.Data.Value;
        const float speed = 1.4f;
        float step = Gait.StepLength(speed);
        var pose = BodyPose.Walking(0.25f, step, HumanWalk.LawHeight(body.PartJoints()));
        var ragdoll = BodyPose.Walking(0.25f, step, body.Height);
        var parts = HumanWalk.Parts(pose, body.PartJoints());
        var bones = HumanWalk.Bones(parts, Human.BoneParts, Human.BoneCount);
        Vector3 Joint(string name)
        {
            int b = d.Named(name);
            return Vector3.Transform(body.Heads[b], bones[b]);
        }
        // The foot's joint, where the leg reaches the foot: the picture's foot, and the law's. The shoe's own toes
        // ride without an ankle joint, so their pixels are measured in the picture test instead.
        float left = Joint("foot_l").Z, right = Joint("foot_r").Z;
        // The ragdoll's ankles at the same pose, from the plan: the law's own feet, which the picture must follow.
        var plan = BodyPlan.For(body.Height, body.Kilograms);
        var at = new Vector3[BodyPlan.Count];
        var turn = new Quaternion[BodyPlan.Count];
        BodyPose.Place(plan, Vector3.Zero, 0f, ragdoll, at, turn);
        float Ankle(PartId shank)
            => (at[(int)shank] + Vector3.Transform(new Vector3(0f, 0.039f * body.Height, 0f) - plan[(int)shank].Centre, turn[(int)shank])).Z;
        float lawApart = Ankle(PartId.ShankL) - Ankle(PartId.ShankR);
        output.WriteLine($"{body.Height:F3} m: left foot {left:F3} m, right {right:F3} m, apart {left - right:F3} m; "
                       + $"the ragdoll's ankles {lawApart:F3} m apart; the step {step:F3} m");
        // The picture's feet are the ragdoll's within 5 per cent (the legs of the fitted body differ from the plan's by
        // a few per cent), and about a step apart: the knee's 5 degrees in stance shorten a straight leg's span.
        Assert.InRange(left - right, lawApart * 0.95f, lawApart * 1.05f);
        Assert.InRange(left - right, step * 0.9f, step * 1.1f);
    }

    [Fact]
    public void A_walkers_heel_comes_down_on_the_update_its_step_is_heard()
    {
        var body = Fitted(1.72f);
        var d = Human.Data.Value;
        var bind = body.Standing();
        const float speed = 1.4f;
        const double hz = 60.0;
        var clock = new SteppedAudioClock();
        var stride = new StrideAccumulator { Clock = clock };
        var at = Vector3.Zero;
        var velocity = new Vector3(0f, 0f, speed);
        int heard = 0, matched = 0;
        for (int i = 1; i <= (int)(10.0 * hz); i++)
        {
            clock.Now = i / hz;
            at += velocity * (float)(1.0 / hz);
            var fall = stride.Update(at, velocity, isGrounded: true, Quaternion.Identity);
            if (!fall.Stepped) continue;
            heard++;
            // The picture is at the phase the same accumulator gives; its heel is a quarter or three quarters.
            float phase = stride.StridePhase;
            float heel = phase < 0.5f ? 0.25f : 0.75f;
            if (MathF.Abs(phase - heel) > 0.02f) continue;
            matched++;
            var pose = HumanWalk.Pose(phase, stride.StepMetres, body.PartJoints(), blend: 1f);
            var bones = HumanWalk.Bones(HumanWalk.Parts(pose, body.PartJoints()), Human.BoneParts, Human.BoneCount);
            var skinned = body.Skinned(bind, bones);
            float Foot(params string[] names)
            {
                var bones = names.Select(d.Named).ToArray();
                return d.Drawn.Where(v => bones.Contains(d.Heaviest[v])).Average(v => skinned[v].Z);
            }
            float left = Foot("foot_l", "ball_l"), right = Foot("foot_r", "ball_r");
            // The accumulator's first footfall is the right foot's (-x), so phase 0.75 has the right ahead, and
            // phase 0.25 the left; the foot heard on that side is the foot drawn forward.
            bool rightHeard = fall.StepPosition.X < at.X;
            Assert.Equal(rightHeard, right > left);
        }
        output.WriteLine($"{heard} footfalls heard in 10 s at {speed} m/s, {matched} within a frame of a quarter phase");
        Assert.InRange(heard, 18, 22);
        Assert.Equal(heard, matched);
    }

    [Fact]
    public void A_still_person_stands_and_a_stopped_walk_eases_over_about_a_step()
    {
        var clock = new SteppedAudioClock();
        var others = new OtherBodies { Clock = clock };
        var snapshot = new WorldSnapshot();
        var def = new EntityDefinition
        {
            EntityId = 2, Type = EntityType.Player,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(0.6f, 1.8f, 0.6f), IsSolid = true },
            Material = new MaterialComponent { Material = "Concrete", Variant = "0" },
        };
        var body = new EntitySnapshot
        {
            Id = 2, Definition = def,
            Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity, Scale = Vector3.One },
            Velocity = new Vector3(0f, 0f, 1.4f),
        };
        snapshot.Entities[2] = body;
        snapshot.DynamicEntities.Add(body);

        var at = Vector3.Zero;
        for (int i = 1; i <= 60; i++)
        {
            clock.Now = i / 60.0;
            at += new Vector3(0f, 0f, 1.4f / 60f);
            body.Transform.Position = at;
            snapshot.Entities[2] = body;
            snapshot.DynamicEntities[0] = body;
            others.Update(snapshot, localPlayerId: 1);
        }
        var walking = others.WalkOf(2);
        Assert.True(walking.HasValue);
        Assert.Equal(1f, walking!.Value.Blend, 3);

        // Stopped: the picture's legs come together over half a second, not at once.
        body.Velocity = Vector3.Zero;
        clock.Now += 1.0 / 60.0;
        snapshot.Entities[2] = body;
        snapshot.DynamicEntities[0] = body;
        others.Update(snapshot, localPlayerId: 1);
        float first = others.WalkOf(2)!.Value.Blend;
        Assert.InRange(first, 0.9f, 1f);
        for (int i = 0; i < 31; i++)
        {
            clock.Now += 1.0 / 60.0;
            others.Update(snapshot, localPlayerId: 1);
        }
        float after = others.WalkOf(2)!.Value.Blend;
        output.WriteLine($"blend {first:F3} after one stopped update, {after:F3} after half a second");
        Assert.InRange(after, 0f, 0.05f);

        // A body never seen walking stands at once.
        var still = new OtherBodies { Clock = clock };
        body.Transform.Position = Vector3.Zero;
        snapshot.Entities[2] = body;
        snapshot.DynamicEntities[0] = body;
        still.Update(snapshot, localPlayerId: 1);
        Assert.Equal(0f, still.WalkOf(2)!.Value.Blend);
    }

    private static bool IsIdentity(Matrix4x4 m)
        => m.M11 is > 0.99999f and < 1.00001f && m.M22 is > 0.99999f and < 1.00001f && m.M33 is > 0.99999f and < 1.00001f
        && MathF.Abs(m.M41) < 1e-4f && MathF.Abs(m.M42) < 1e-4f && MathF.Abs(m.M43) < 1e-4f;
}
