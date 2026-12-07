using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>Simple meshes in game coordinates, with a normal per face, for the spike and the tests.</summary>
public static class Shapes
{
    /// <summary>A box centred on the origin with the given full size: four vertices a face so each face is flat.</summary>
    public static (Vector3[] Positions, Vector3[] Normals, int[] Indices) Box(Vector3 size)
    {
        Vector3 h = size / 2;
        Vector3[] faces = { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitY, -Vector3.UnitY, Vector3.UnitZ, -Vector3.UnitZ };
        var positions = new List<Vector3>();
        var normals = new List<Vector3>();
        var indices = new List<int>();
        foreach (var n in faces)
        {
            // Two axes across the face, chosen so u x v = n and the triangles wind counter-clockwise from outside.
            Vector3 u = MathF.Abs(n.Z) > 0.5f ? Vector3.UnitX : Vector3.UnitZ;
            Vector3 v = Vector3.Cross(n, u);
            u = Vector3.Cross(v, n);
            int b = positions.Count;
            foreach (var (su, sv) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) })
            {
                positions.Add((n + u * su + v * sv) * h);
                normals.Add(n);
            }
            indices.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 });
        }
        return (positions.ToArray(), normals.ToArray(), indices.ToArray());
    }
}
