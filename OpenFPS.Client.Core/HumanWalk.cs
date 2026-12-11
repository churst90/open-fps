using System.Numerics;
using OpenFPS.Graphics;
using OpenFPS.Physics;

namespace OpenFPS.Client.Core;

/// <summary>
/// The walk's one law on a drawn body (docs/GRAPHICS.md, stage 7 step 2). <see cref="BodyPose.Walking"/> gives the
/// eleven parts of the body plan their angles; here they become one matrix a part, taking the bind skin (a body as
/// step 1 stood it) to the pose, by turning each part about its own joint in the body's fitted skeleton, and then one
/// matrix a skeleton bone, by the table in <see cref="Human"/>. The picture therefore moves with the ragdoll's walk and
/// no other: the same angles the sound's footsteps are timed by.
/// </summary>
public static class HumanWalk
{
    // Each part's parent, from the plan (the tree does not depend on height or mass).
    private static readonly PartId?[] Parent = BodyPlan.For(BodyConstants.PersonHeight, BodyConstants.PersonMassKg)
        .Select(p => p.Parent).ToArray();

    // The hip joint's height as a fraction of height, as the plan has it: the law sizes a leg by it.
    private static readonly float HipFraction = BodyPlan.For(1f, 1f)[(int)PartId.ThighL].JointAt.Y;

    /// <summary>
    /// The height to give <see cref="BodyPose.Walking"/> for this body: the law makes its legs from a height alone, so a
    /// fitted body whose hips stand at a different fraction of its height than the plan's walks on the legs it has, and
    /// its feet come a step apart as the step says. For a body of the plan's proportions it is the body's height.
    /// </summary>
    public static float LawHeight(IReadOnlyList<Vector3> joints) => joints[(int)PartId.ThighL].Y / HipFraction;

    /// <summary>
    /// The pose at a stride phase (<see cref="BodyPose.Walking"/>) eased towards standing by <paramref name="blend"/>:
    /// 1 is the walk, 0 the standing pose, and between the joints turn and the hips lift back with it.
    /// </summary>
    public static BodyPose Pose(float phase, float stepMetres, IReadOnlyList<Vector3> joints, float blend)
    {
        var pose = BodyPose.Walking(phase, stepMetres, LawHeight(joints));
        blend = Math.Clamp(blend, 0f, 1f);
        if (blend >= 1f) return pose;
        for (int i = 0; i < pose.Joint.Length; i++)
            pose.Joint[i] = Quaternion.Slerp(Quaternion.Identity, pose.Joint[i], blend);
        pose.HipsLift *= blend;
        return pose;
    }

    /// <summary>
    /// One matrix a body-plan part, in part order, taking the bind skin to where the pose puts that part. A part turns
    /// by its joint rotation about its own joint (<paramref name="joints"/>, from <see cref="Human.PartJoints"/>), and
    /// goes where its parent's matrix takes it: the same chain <see cref="BodyPose.Place"/> walks for the ragdoll, on
    /// the fitted skeleton's joints in place of the plan's. The hips are lifted as the pose says. The standing pose is
    /// the identity for every part. <paramref name="into"/> is filled, so a frame need not make an array.
    /// </summary>
    public static Matrix4x4[] Parts(BodyPose pose, IReadOnlyList<Vector3> joints, Matrix4x4[] into)
    {
        for (int i = 0; i < BodyPlan.Count; i++)
        {
            var at = joints[i];
            var m = Matrix4x4.CreateTranslation(-at) * Matrix4x4.CreateFromQuaternion(pose.Joint[i])
                  * Matrix4x4.CreateTranslation(at);
            into[i] = Parent[i] is { } parent ? m * into[(int)parent] : m * Matrix4x4.CreateTranslation(0f, pose.HipsLift, 0f);
        }
        return into;
    }

    /// <summary>The same into a new array, for a test or a single picture.</summary>
    public static Matrix4x4[] Parts(BodyPose pose, IReadOnlyList<Vector3> joints)
        => Parts(pose, joints, new Matrix4x4[BodyPlan.Count]);

    /// <summary>The skeleton's bones from the parts: each bone's matrix is its part's, by <see cref="Human.BoneParts"/>.</summary>
    public static Matrix4x4[] Bones(Matrix4x4[] parts, IReadOnlyList<int> bonePart, int boneCount)
    {
        var bones = new Matrix4x4[boneCount];
        for (int b = 0; b < boneCount; b++) bones[b] = parts[bonePart[b]];
        return bones;
    }
}
