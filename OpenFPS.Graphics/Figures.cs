using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Stand-in shapes for stage 2 (docs/GRAPHICS.md): a box, and a person as two boxes, clothes and a head, standing on
/// their feet at the origin. Stage 7 makes people from their parameters; until then a figure says who stands where.
/// </summary>
public static class Figures
{
    /// <summary>A person's size when their collider gives none, metres across, up and front to back.</summary>
    public static readonly Vector3 PersonSize = new(0.5f, 1.8f, 0.35f);

    /// <summary>The materials of <see cref="Person"/>'s two surfaces, in order: clothes, then skin.</summary>
    public static readonly IReadOnlyList<string> PersonMaterials = new[] { "Fabric", "Skin" };

    /// <summary>
    /// A person of <paramref name="size"/>, feet at the origin, facing +z: a body to the shoulders in clothes and a
    /// head on it. The head is an eighth of the height, as an adult's is, and as wide as it is deep.
    /// </summary>
    public static MeshAsset Person(Vector3 size)
    {
        float head = size.Y / 8f;
        float shoulders = size.Y - head;
        float headWide = MathF.Min(head * 0.75f, size.X);
        return Blocks(
            (new Vector3(-size.X / 2f, 0f, -size.Z / 2f), new Vector3(size.X / 2f, shoulders, size.Z / 2f), 0),
            (new Vector3(-headWide / 2f, shoulders, -headWide / 2f), new Vector3(headWide / 2f, size.Y, headWide / 2f), 1));
    }

    /// <summary>A box of <paramref name="size"/> about the origin, one surface, as a collider box is.</summary>
    public static MeshAsset Box(Vector3 size) => Blocks((-size / 2f, size / 2f, 0));

    /// <summary>Boxes from their corners, each its surface, wound counter-clockwise seen from outside.</summary>
    public static MeshAsset Blocks(params (Vector3 Min, Vector3 Max, byte Surface)[] boxes)
    {
        var vertices = new List<Vector3>();
        var indices = new List<int>();
        var surfaces = new List<byte>();
        foreach (var (lo, hi, surface) in boxes)
        {
            // Each face as its four corners, counter-clockwise seen from outside along its normal.
            Face(new(hi.X, lo.Y, lo.Z), new(hi.X, hi.Y, lo.Z), new(hi.X, hi.Y, hi.Z), new(hi.X, lo.Y, hi.Z)); // +x
            Face(new(lo.X, lo.Y, hi.Z), new(lo.X, hi.Y, hi.Z), new(lo.X, hi.Y, lo.Z), new(lo.X, lo.Y, lo.Z)); // -x
            Face(new(lo.X, hi.Y, lo.Z), new(lo.X, hi.Y, hi.Z), new(hi.X, hi.Y, hi.Z), new(hi.X, hi.Y, lo.Z)); // +y
            Face(new(lo.X, lo.Y, lo.Z), new(hi.X, lo.Y, lo.Z), new(hi.X, lo.Y, hi.Z), new(lo.X, lo.Y, hi.Z)); // -y
            Face(new(lo.X, lo.Y, hi.Z), new(hi.X, lo.Y, hi.Z), new(hi.X, hi.Y, hi.Z), new(lo.X, hi.Y, hi.Z)); // +z
            Face(new(hi.X, lo.Y, lo.Z), new(lo.X, lo.Y, lo.Z), new(lo.X, hi.Y, lo.Z), new(hi.X, hi.Y, lo.Z)); // -z

            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                int i = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                indices.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
                surfaces.Add(surface); surfaces.Add(surface);
            }
        }
        return new MeshAsset(vertices.ToArray(), indices.ToArray(), surfaces.ToArray(), closed: true, convex: boxes.Length == 1);
    }
}
