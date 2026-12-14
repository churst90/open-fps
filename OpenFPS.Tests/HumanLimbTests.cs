using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A person's limbs keep their size through the walk (docs/GRAPHICS.md, stage 7): posed across the population's spread
/// (thinnest, heaviest, tallest, shortest, and one between) at the game's own walking stride, a leg reaches no further
/// from its hip than it did standing, the skin's edges stretch no more than the hip weights allow, and the body's
/// volume stays where it was.
/// </summary>
public class HumanLimbTests(ITestOutputHelper output)
{
    private static IEnumerable<(string Name, Population.Person Person)> Spread()
    {
        Population.Person? thin = null, heavy = null, tall = null, shortest = null;
        for (int id = 0; id < 20000; id++)
        {
            var p = Population.Of(id);
            if (thin is null || p.BodyMassIndex < thin.Value.BodyMassIndex) thin = p;
            if (heavy is null || p.BodyMassIndex > heavy.Value.BodyMassIndex) heavy = p;
            if (tall is null || p.Metres > tall.Value.Metres) tall = p;
            if (shortest is null || p.Metres < shortest.Value.Metres) shortest = p;
        }
        yield return ("thin", thin!.Value);
        yield return ("heavy", heavy!.Value);
        yield return ("tall", tall!.Value);
        yield return ("short", shortest!.Value);
        yield return ("mid", Population.Of(7));
    }

    private static float Volume(Human.Baked d, Vector3[] p)
    {
        float v = 0f;
        foreach (var q in d.Quads)
            v += Vector3.Dot(p[q.A], Vector3.Cross(p[q.B], p[q.C])) + Vector3.Dot(p[q.A], Vector3.Cross(p[q.C], p[q.D]));
        return MathF.Abs(v) / 6f;
    }

    [Fact]
    public void Limbs_keep_their_length_and_the_hip_its_skin_through_the_walk()
    {
        var d = Human.Data.Value;
        var edges = new List<(int A, int B)>();
        foreach (var q in d.Quads) { edges.Add((q.A, q.B)); edges.Add((q.B, q.C)); edges.Add((q.C, q.D)); edges.Add((q.D, q.A)); }
        float fixedStep = Gait.StepLength(1.4f);
        float lowSwing = 999f, highSwing = 0f;
        foreach (var (name, person) in Spread())
        {
            // The step is the body's own: the law's for this person's hip height, as the game walks them.
            float step = Gait.StepLength(1.4f, Gait.LegOf(person.Metres));
            var (_, body) = Human.Fit(person);
            var bind = body.Standing();
            var joints = body.PartJoints();
            Vector3 hip = joints[(int)PartId.ThighR];
            int[] leg = d.Drawn.Where(v => d.Heaviest[v] >= 0 && d.Bones[d.Heaviest[v]].Name is "thigh_r" or "calf_r" or "foot_r" or "ball_r").ToArray();
            float restReach = leg.Max(v => Vector3.Distance(bind[v], hip));
            float restVolume = Volume(d, bind);
            float Swing(float stepMetres)
            {
                float most = 0f;
                for (int k = 0; k < 16; k++)
                {
                    // Placed about the hips, so the thigh's own swing is the rotation about the side axis.
                    var q = Quaternion.CreateFromRotationMatrix(HumanWalk.Parts(HumanWalk.Pose(k / 16f, stepMetres, joints, 1f), joints)[(int)PartId.ThighR]);
                    most = MathF.Max(most, MathF.Abs(2f * MathF.Atan2(q.X, q.W)) * 180f / MathF.PI);
                }
                return most;
            }
            float swing = Swing(step), swingFixed = Swing(fixedStep);
            lowSwing = MathF.Min(lowSwing, swing); highSwing = MathF.Max(highSwing, swing);
            float reach = 0f, volumeLow = 1f, volumeHigh = 1f, crotch = 0f, anyEdge = 0f;
            for (int k = 0; k < 16; k++)
            {
                var parts = HumanWalk.Parts(HumanWalk.Pose(k / 16f, step, joints, 1f), joints);
                var moved = body.Skinned(bind, HumanWalk.Bones(parts, Human.BoneParts, Human.BoneCount));
                var hipNow = Vector3.Transform(hip, parts[(int)PartId.ThighR]);
                reach = MathF.Max(reach, leg.Max(v => Vector3.Distance(moved[v], hipNow)) / restReach);
                float volume = Volume(d, moved) / restVolume;
                volumeLow = MathF.Min(volumeLow, volume); volumeHigh = MathF.Max(volumeHigh, volume);
                foreach (var (a, b) in edges)
                {
                    float r0 = Vector3.Distance(bind[a], bind[b]);
                    if (r0 < 0.004f) continue;
                    float r = Vector3.Distance(moved[a], moved[b]) / r0;
                    anyEdge = MathF.Max(anyEdge, r);
                    if (d.Heaviest[a] >= 0 && d.Heaviest[b] >= 0 && d.Bones[d.Heaviest[a]].Name == "pelvis" && d.Bones[d.Heaviest[b]].Name == "pelvis")
                        crotch = MathF.Max(crotch, r);
                }
            }
            output.WriteLine($"{name}: {person.Metres:F2} m, BMI {person.BodyMassIndex:F1}: leg reach from the hip x{reach:F3}, volume x{volumeLow:F3}..{volumeHigh:F3}, "
                           + $"worst edge x{anyEdge:F2}, worst hip edge x{crotch:F2}, "
                           + $"step {step:F2} m (was {fixedStep:F2}), thigh swing {swing:F1} degrees (was {swingFixed:F1})");
            Assert.True(reach < 1.02f, $"{name}: the leg reaches x{reach:F3} of its standing length from the hip");
            Assert.InRange(volumeLow, 0.9f, 1.1f);
            Assert.InRange(volumeHigh, 0.9f, 1.1f);
            // The hip's edges were stretched to 2.54 times by the file's weights; the softened band holds them under 2.3.
            Assert.True(crotch < 2.3f, $"{name}: hip edge x{crotch:F2}");
            Assert.True(anyEdge < 2.6f, $"{name}: an edge x{anyEdge:F2}");
        }
        // On a fixed step the short and heavy bodies swung the thigh 31 to 36 degrees against 19 on the tall; on their own
        // step they swing 21.5 to 24.3.
        Assert.True(highSwing - lowSwing < 4f, $"the thigh swings {lowSwing:F1} to {highSwing:F1} degrees across the bodies");
    }
}
