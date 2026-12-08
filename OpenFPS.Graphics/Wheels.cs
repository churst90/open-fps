using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// One wheel as the picture draws it, in its body's frame (x right, y up from the road, z forward): where its hub
/// is, the tyre's size, and how it is turned (docs/GRAPHICS.md 7.4, step 1).
/// </summary>
/// <param name="Centre">The hub's centre, m: half the track out from the centre line, the tyre's radius up, and
/// the axle's place along the body.</param>
/// <param name="Radius">The tyre's unloaded radius, m (its size code's rim plus sidewall).</param>
/// <param name="Width">The tyre's section width, m.</param>
/// <param name="RimRadius">The rim's radius, m (half its diameter from the tyre's size code).</param>
/// <param name="Spin">Radians turned forward about the axle, carried by the client between the wire's states.</param>
/// <param name="Steer">Radians turned to the left of straight ahead, as the wire's SwivelRad gives it.</param>
public readonly record struct Wheel(Vector3 Centre, float Radius, float Width, float RimRadius, float Spin, float Steer);

/// <summary>
/// The laws of the wheels the picture draws (docs/GRAPHICS.md 7.4, steps 1 to 3), in the engine's frame. A wheel
/// rolls forward about the body's +x, so a point on its top moves forward; a positive steer turns it to the left,
/// which is a turn about -y.
/// </summary>
public static class Wheels
{
    /// <summary>The wheel's turn in its body's frame: the spin about its axle, then the steer about the vertical.</summary>
    public static Quaternion Rotation(in Wheel wheel)
        => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -wheel.Steer)
         * Quaternion.CreateFromAxisAngle(Vector3.UnitX, wheel.Spin);

    /// <summary>
    /// A tyre and a rim from a tyre's size, built for one size and reused by every wheel of it: a tyre as a tube
    /// of the unloaded radius and section width with its two sidewalls, and a rim as a solid disc inside it, its
    /// radius the rim's own. Built off the render thread; the scene makes a mesh of each wheel from it.
    /// </summary>
    internal sealed record Geometry(Vector3[] TyrePositions, Vector3[] TyreNormals, int[] TyreIndices,
                                    Vector3[] RimPositions, Vector3[] RimNormals, int[] RimIndices)
    {
        /// <summary>Sides a tyre and rim are drawn with, a choice: 24 holds a 0.35 m wheel's edge to a pixel at 5 m.</summary>
        public const int Sides = 24;

        public static Geometry Of(float radius, float width, float rimRadius)
        {
            float half = width * 0.5f;
            float rim = Math.Clamp(rimRadius, 0.02f, radius * 0.95f);
            float rimHalf = half * 0.96f;
            // The rim overlaps the tyre's hole by 2 mm, a choice, so no gap is seen through it.
            float rimOuter = rim + 0.002f;

            var tyre = new Builder();
            var metal = new Builder();
            for (int i = 0; i < Sides; i++)
            {
                float a0 = 2f * MathF.PI * i / Sides, a1 = 2f * MathF.PI * (i + 1) / Sides;
                float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0), c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                var n0 = new Vector3(0f, c0, s0);
                var n1 = new Vector3(0f, c1, s1);

                // The tread, a tube's outside, and the two sidewalls as rings from the rim to the tread.
                tyre.Quad(new(-half, radius * c0, radius * s0), new(-half, radius * c1, radius * s1),
                          new(half, radius * c1, radius * s1), new(half, radius * c0, radius * s0), n0, n1, n1, n0);
                tyre.Quad(new(half, rim * c0, rim * s0), new(half, rim * c1, rim * s1),
                          new(half, radius * c1, radius * s1), new(half, radius * c0, radius * s0),
                          Vector3.UnitX, Vector3.UnitX, Vector3.UnitX, Vector3.UnitX);
                tyre.Quad(new(-half, rim * c0, rim * s0), new(-half, rim * c1, rim * s1),
                          new(-half, radius * c1, radius * s1), new(-half, radius * c0, radius * s0),
                          -Vector3.UnitX, -Vector3.UnitX, -Vector3.UnitX, -Vector3.UnitX);

                // The rim: a short cylinder with a cap at each end, the caps what a side view sees.
                metal.Quad(new(-rimHalf, rimOuter * c0, rimOuter * s0), new(-rimHalf, rimOuter * c1, rimOuter * s1),
                           new(rimHalf, rimOuter * c1, rimOuter * s1), new(rimHalf, rimOuter * c0, rimOuter * s0),
                           n0, n1, n1, n0);
                metal.Triangle(new(rimHalf, 0f, 0f), new(rimHalf, rimOuter * c0, rimOuter * s0),
                               new(rimHalf, rimOuter * c1, rimOuter * s1), Vector3.UnitX);
                metal.Triangle(new(-rimHalf, 0f, 0f), new(-rimHalf, rimOuter * c1, rimOuter * s1),
                               new(-rimHalf, rimOuter * c0, rimOuter * s0), -Vector3.UnitX);
            }
            return new Geometry(tyre.Positions.ToArray(), tyre.Normals.ToArray(), tyre.Indices.ToArray(),
                                metal.Positions.ToArray(), metal.Normals.ToArray(), metal.Indices.ToArray());
        }

        private sealed class Builder
        {
            public readonly List<Vector3> Positions = new(), Normals = new();
            public readonly List<int> Indices = new();

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                             Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
            {
                int i = Positions.Count;
                Positions.Add(a); Positions.Add(b); Positions.Add(c); Positions.Add(d);
                Normals.Add(na); Normals.Add(nb); Normals.Add(nc); Normals.Add(nd);
                Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
                Indices.Add(i); Indices.Add(i + 2); Indices.Add(i + 3);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
            {
                int i = Positions.Count;
                Positions.Add(a); Positions.Add(b); Positions.Add(c);
                Normals.Add(n); Normals.Add(n); Normals.Add(n);
                Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
            }
        }
    }
}
