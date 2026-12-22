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
public readonly record struct Wheel(Vector3 Centre, float Radius, float Width, float RimRadius, float Spin, float Steer,
                                    int Tyres = 1);

/// <summary>
/// A rim's face: a plain disc, a cast wheel's five spokes, or a pressed steel wheel's ring of hand holes; then the
/// styles of each era (docs/GRAPHICS.md 7.4): the 1960s-70s Rally, Mag5, Slot5 and DogDish, a Cover (hubcap) of the
/// 1950s-80s, a Mesh, the modern Spoke10 and Split5, a Wire wheel and a pickup's Lug8; and the cycle and motorcycle
/// wheels BikeSpoke, MotoCast and MotoWire, which nothing wears yet.
/// </summary>
public enum RimKind
{
    Disc, Alloy, Steel,
    Rally, Mag5, Slot5, DogDish, Cover, Mesh, Spoke10, Split5, Wire, Lug8,
    BikeSpoke, MotoCast, MotoWire,
    Budd,
}

/// <summary>A body's rims: their face and its paint, and the paint of the bright trim (a lip, a cap, nuts) of a style
/// that has one, the face's own where it has none given.</summary>
public readonly record struct Rim(RimKind Kind, Paint Paint, Paint? Trim = null)
{
    public Paint TrimPaint => Trim ?? Paint;
}

/// <summary>
/// The laws of the wheels the picture draws (docs/GRAPHICS.md 7.4, steps 1 to 3), in the engine's frame. A wheel
/// rolls forward about the body's +x, so a point on its top moves forward; a positive steer turns it to the left,
/// which is a turn about -y.
/// </summary>
public static partial class Wheels
{
    /// <summary>
    /// The rim the vehicle with entity id <paramref name="id"/> wears from <paramref name="rims"/>: the same on every
    /// client and every run, picked by the id's own mix, not the paint's, so a colour does not go with a style.
    /// </summary>
    public static Rim? RimOf(IReadOnlyList<Rim>? rims, int id)
        => rims is { Count: > 0 } ? rims[Math.Min(rims.Count - 1, (int)(Paints.Unit(unchecked(id * 0x2545F491 + 0x1B873593)) * rims.Count))] : null;

    /// <summary>The wheel's turn in its body's frame: the spin about its axle, then the steer about the vertical.</summary>
    public static Quaternion Rotation(in Wheel wheel)
        => Quaternion.CreateFromAxisAngle(Vector3.UnitY, -wheel.Steer)
         * Quaternion.CreateFromAxisAngle(Vector3.UnitX, wheel.Spin);

    /// <summary>
    /// A tyre and a rim from a tyre's size, built for one size and reused by every wheel of it: a tyre as a tube
    /// of the unloaded radius and section width with its two sidewalls, and a rim inside it, its radius the rim's
    /// own: a solid disc, or a face of spokes over a dark well (<see cref="RimKind"/>), and for a style with a second
    /// finish a trim mesh besides. Built off the render thread; the scene makes a mesh of each wheel from it.
    /// </summary>
    internal sealed partial record Geometry(Vector3[] TyrePositions, Vector3[] TyreNormals, int[] TyreIndices,
                                            Vector3[] RimPositions, Vector3[] RimNormals, int[] RimIndices,
                                            Vector3[] TrimPositions, Vector3[] TrimNormals, int[] TrimIndices)
    {
        /// <summary>Sides a tyre and rim are drawn with, a choice: 24 holds a 0.35 m wheel's edge to a pixel at 5 m.</summary>
        public const int Sides = 24;

        /// <summary>Clear gap between the two tyres of a dual wheel, m: a 295/75R22.5's 13.2 in minimum dual
        /// spacing less its 0.295 m section width (Accuride/Tire &amp; Rim Association tables).</summary>
        public const float DualGap = 0.0403f;

        /// <summary>A spoked face, in fractions of the rim's radius: the spokes, the hub's and the lip's radii, the
        /// share of the lip's circle the spokes cover, and how deep the well behind them is, m. Chosen: a cast wheel's
        /// five broad spokes, and a steel wheel's ring of ten hand holes, shallow, between a wide centre and rim.</summary>
        private readonly record struct Face(int Spokes, float Hub, float Lip, float Share, float Depth);

        private static readonly Face AlloyFace = new(5, 0.28f, 0.86f, 0.38f, 0.045f);
        private static readonly Face SteelFace = new(10, 0.45f, 0.72f, 0.70f, 0.025f);

        // A tyre's cross-section from the bead (Up 0, at the rim) to the tread (Up 1), each point's half width a share of
        // the section's: widest near mid-height and rounded at the shoulder into a crown 0.8 of the section wide, a
        // choice judged from passenger radials' cut sections. A flat sidewall shaded as one plane, the lit ground's
        // colour across the whole face; a curved one shades as a tyre.
        private static readonly (float Up, float Half)[] Section =
            [(0f, 0.96f), (0.2f, 0.995f), (0.45f, 1f), (0.7f, 0.975f), (0.85f, 0.93f), (0.95f, 0.86f), (1f, 0.8f)];

        // A sidewall ring of the section: its offset along the axle, its radius, and its normal as (along the axle,
        // outward), square to the curve through its neighbours.
        private static (float X, float R, Vector2 Normal) Wall(int k, float side, float half, float rim, float radius)
        {
            static Vector2 At(int i, float half, float rim, float radius)
                => new(half * Section[i].Half, rim + (radius - rim) * Section[i].Up);
            var before = At(Math.Max(k - 1, 0), half, rim, radius);
            var after = At(Math.Min(k + 1, Section.Length - 1), half, rim, radius);
            var along = after - before;
            var normal = Vector2.Normalize(new Vector2(along.Y, -along.X));
            var here = At(k, half, rim, radius);
            return (side * here.X, here.Y, new Vector2(side * normal.X, normal.Y));
        }

        public static Geometry Of(float radius, float width, float rimRadius, RimKind kind = RimKind.Disc, int tyres = 1)
        {
            float half = width * 0.5f;
            float rim = Math.Clamp(rimRadius, 0.02f, radius * 0.95f);
            float rimHalf = half * 0.96f;
            // The rim overlaps the tyre's hole by 2 mm, a choice, so no gap is seen through it.
            float rimOuter = rim + 0.002f;

            var tyre = new Builder();
            var metal = new Builder();
            var trim = new Builder();
            int count = Math.Clamp(tyres, 1, 2);
            float pitch = width + DualGap;
            for (int wheel = 0; wheel < count; wheel++)
            {
                float offset = count == 1 ? 0f : (wheel == 0 ? -0.5f : 0.5f) * pitch;
                tyre.Shift = metal.Shift = trim.Shift = new Vector3(offset, 0f, 0f);
                for (int i = 0; i < Sides; i++)
                {
                    float a0 = 2f * MathF.PI * i / Sides, a1 = 2f * MathF.PI * (i + 1) / Sides;
                    float c0 = MathF.Cos(a0), s0 = MathF.Sin(a0), c1 = MathF.Cos(a1), s1 = MathF.Sin(a1);
                    var n0 = new Vector3(0f, c0, s0);
                    var n1 = new Vector3(0f, c1, s1);

                    // The tread, a tube's outside as wide as the section's crown, and the two sidewalls in the section's
                    // curve from the rim to the shoulder.
                    float tread = half * Section[^1].Half;
                    tyre.Quad(new(-tread, radius * c0, radius * s0), new(-tread, radius * c1, radius * s1),
                              new(tread, radius * c1, radius * s1), new(tread, radius * c0, radius * s0), n0, n1, n1, n0);
                    foreach (float side in new[] { -1f, 1f })
                        for (int k = 0; k + 1 < Section.Length; k++)
                        {
                            var (x0, r0, m0) = Wall(k, side, half, rim, radius);
                            var (x1, r1, m1) = Wall(k + 1, side, half, rim, radius);
                            tyre.Quad(new(x0, r0 * c0, r0 * s0), new(x0, r0 * c1, r0 * s1),
                                      new(x1, r1 * c1, r1 * s1), new(x1, r1 * c0, r1 * s0),
                                      new(m0.X, m0.Y * c0, m0.Y * s0), new(m0.X, m0.Y * c1, m0.Y * s1),
                                      new(m1.X, m1.Y * c1, m1.Y * s1), new(m1.X, m1.Y * c0, m1.Y * s0));
                        }

                    // The rim: a short cylinder with a cap at each end, the caps what a side view sees.
                    metal.Quad(new(-rimHalf, rimOuter * c0, rimOuter * s0), new(-rimHalf, rimOuter * c1, rimOuter * s1),
                               new(rimHalf, rimOuter * c1, rimOuter * s1), new(rimHalf, rimOuter * c0, rimOuter * s0),
                               n0, n1, n1, n0);
                    if (kind != RimKind.Disc) continue;
                    metal.Triangle(new(rimHalf, 0f, 0f), new(rimHalf, rimOuter * c0, rimOuter * s0),
                                   new(rimHalf, rimOuter * c1, rimOuter * s1), Vector3.UnitX);
                    metal.Triangle(new(-rimHalf, 0f, 0f), new(-rimHalf, rimOuter * c1, rimOuter * s1),
                                   new(-rimHalf, rimOuter * c0, rimOuter * s0), -Vector3.UnitX);
                }
                if (kind is RimKind.Alloy or RimKind.Steel)
                    foreach (float side in new[] { -1f, 1f })
                        Spoked(tyre, metal, kind == RimKind.Alloy ? AlloyFace : SteelFace, side, rimHalf, rimOuter);
                else if (kind != RimKind.Disc)
                    foreach (float side in new[] { -1f, 1f })
                        new Styled(tyre, metal, trim, side, rimHalf, rimOuter).Draw(kind);
            }
            return new Geometry(tyre.Positions.ToArray(), tyre.Normals.ToArray(), tyre.Indices.ToArray(),
                                metal.Positions.ToArray(), metal.Normals.ToArray(), metal.Indices.ToArray(),
                                trim.Positions.ToArray(), trim.Normals.ToArray(), trim.Indices.ToArray());
        }

        // One face of a spoked rim, at the side of the axle side gives: the lip and the hub flush with the rim's end,
        // the spokes between them, and walls down from each into a well whose floor, in the tyre's dark rubber, is
        // what the holes show.
        private static void Spoked(Builder tyre, Builder metal, Face f, float side, float rimHalf, float rim)
        {
            var outward = new Vector3(side, 0f, 0f);
            float depth = MathF.Min(f.Depth, rimHalf * 0.8f);
            float face = side * rimHalf, back = side * (rimHalf - depth);
            float hub = f.Hub * rim, lip = f.Lip * rim;
            static Vector3 At(float x, float r, float a) => new(x, r * MathF.Cos(a), r * MathF.Sin(a));
            static Vector3 Radial(float a) => new(0f, MathF.Cos(a), MathF.Sin(a));
            for (int i = 0; i < Sides; i++)
            {
                float a0 = 2f * MathF.PI * i / Sides, a1 = 2f * MathF.PI * (i + 1) / Sides;
                // The lip, from the rim's edge in, and its inside wall down to the well.
                metal.Facing(At(face, lip, a0), At(face, rim, a0), At(face, rim, a1), At(face, lip, a1), outward);
                var aMid = 0.5f * (a0 + a1);
                metal.Facing(At(face, lip, a0), At(face, lip, a1), At(back, lip, a1), At(back, lip, a0), -Radial(aMid));
                // The hub, and its wall.
                metal.Facing(At(face, 0f, a0), At(face, hub, a0), At(face, hub, a1), At(face, 0f, a1), outward);
                metal.Facing(At(face, hub, a0), At(face, hub, a1), At(back, hub, a1), At(back, hub, a0), Radial(aMid));
                // The well's floor.
                tyre.Facing(At(back, 0f, a0), At(back, rim, a0), At(back, rim, a1), At(back, 0f, a1), outward);
            }
            // Each spoke as broad along its length as at the lip, so it flares towards the hub, short of meeting the
            // next; a little under the lip and the hub, so their polygons' edges show no gap.
            float outerHalf = f.Share * MathF.PI / f.Spokes;
            float innerHalf = MathF.Min(outerHalf * lip / hub, 0.9f * MathF.PI / f.Spokes);
            float r0 = hub * 0.9f, r1 = MathF.Min(lip + 0.04f * rim, rim);
            float spokeFace = face - side * 0.003f;
            for (int k = 0; k < f.Spokes; k++)
            {
                float a = 2f * MathF.PI * k / f.Spokes;
                Vector3 inL = At(spokeFace, r0, a - innerHalf), inR = At(spokeFace, r0, a + innerHalf);
                Vector3 outL = At(spokeFace, r1, a - outerHalf), outR = At(spokeFace, r1, a + outerHalf);
                metal.Facing(inL, outL, outR, inR, outward);
                // Its two sides, facing away from its middle.
                foreach (var (p, q) in new[] { (inL, outL), (inR, outR) })
                {
                    var n = Vector3.Normalize(Vector3.Cross(q - p, Vector3.UnitX));
                    var middle = At(spokeFace, 0.5f * (r0 + r1), a);
                    if (Vector3.Dot(n, 0.5f * (p + q) - middle) < 0f) n = -n;
                    var pb = new Vector3(back, p.Y, p.Z); var qb = new Vector3(back, q.Y, q.Z);
                    metal.Facing(p, q, qb, pb, n);
                }
            }
        }

        private sealed class Builder
        {
            public readonly List<Vector3> Positions = new(), Normals = new();
            public readonly List<int> Indices = new();
            public Vector3 Shift;

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d,
                             Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd)
            {
                int i = Positions.Count;
                Positions.Add(a + Shift); Positions.Add(b + Shift); Positions.Add(c + Shift); Positions.Add(d + Shift);
                Normals.Add(na); Normals.Add(nb); Normals.Add(nc); Normals.Add(nd);
                Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
                Indices.Add(i); Indices.Add(i + 2); Indices.Add(i + 3);
            }

            // A flat quad seen from the side n points to, whichever way its corners run.
            public void Facing(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), n) < 0f) (b, d) = (d, b);
                Quad(a, b, c, d, n, n, n, n);
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 n)
            {
                int i = Positions.Count;
                Positions.Add(a + Shift); Positions.Add(b + Shift); Positions.Add(c + Shift);
                Normals.Add(n); Normals.Add(n); Normals.Add(n);
                Indices.Add(i); Indices.Add(i + 1); Indices.Add(i + 2);
            }
        }
    }
}
