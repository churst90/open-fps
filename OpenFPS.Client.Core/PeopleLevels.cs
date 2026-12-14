using System.Numerics;
using OpenFPS.Graphics;
using OpenFPS.Physics;

namespace OpenFPS.Client.Core;

/// <summary>
/// The reduced people (docs/GRAPHICS.md, stage 9): <see cref="PeopleLod"/>'s levels, made from the bodies and walk
/// poses the game really draws, so no collapse flips a face on a person who is tall, short, heavy, thin or mid-stride.
/// The spread is built from <see cref="Human"/> at run time, never stored, so a change to the bones or weights
/// changes the levels with it. Making them takes seconds: ask for <see cref="Levels"/> from a job, not a frame.
/// </summary>
public static class PeopleLevels
{
    // Tall, short, heavy and thin of both sexes, as the measured population spans them.
    private static readonly Population.Person[] Bodies =
    {
        new(true, 22f, 1.75f, 57f, 0.73f, 0.265f),
        new(false, 45f, 1.51f, 45f, 0.75f, 0.255f),
        new(true, 50f, 1.88f, 145f, 1.35f, 0.43f),
        new(false, 75f, 1.58f, 105f, 1.24f, 0.41f),
        new(true, 70f, 1.62f, 52f, 0.8f, 0.24f),
        new(false, 25f, 1.78f, 62f, 0.7f, 0.25f),
    };

    // The walk phases the spread poses each body at, a quarter of a stride apart..
    private static readonly float[] Phases = { 0f, 0.25f, 0.5f, 0.75f };

    /// <summary>One body at one pose as base-indexed positions: the standing skin, or mid-walk at a phase.</summary>
    public static Vector3[] Posed(Human body, float? phase)
    {
        var bind = body.Standing();
        if (phase is null) return bind;
        var joints = body.PartJoints();
        var pose = BodyPose.Walking(phase.Value, Gait.StepLength(1.4f), HumanWalk.LawHeight(joints));
        var bones = HumanWalk.Bones(HumanWalk.Parts(pose, joints), Human.BoneParts, Human.BoneCount);
        return body.Skinned(bind, bones);
    }

    /// <summary>The base mesh, each body standing, and each walking at four phases.</summary>
    public static List<Vector3[]> Spread(int bodies = int.MaxValue)
    {
        var spread = new List<Vector3[]> { PeopleLod.BaseMesh() };
        int n = 0;
        foreach (var person in Bodies)
        {
            if (n >= bodies) break;
            var (_, body) = Human.Fit(person);
            spread.Add(Posed(body, null));
            foreach (float phase in Phases) spread.Add(Posed(body, phase));
            n++;
        }
        return spread;
    }

    private static readonly Lazy<PeopleLod.Level[]> Built =
        new(() => PeopleLod.Build(Spread()), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The levels, coarsest last, made the first time they are asked for.</summary>
    public static IReadOnlyList<PeopleLod.Level> Levels => Built.Value;
}
