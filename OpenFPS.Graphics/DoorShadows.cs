using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Door leaves' shadows, grouped by neighbourhood (docs/GRAPHICS.md stage 9): the pieces that move (a world
/// instance's <see cref="GeometryInstance.Owner"/> is not -1) sorted into square cells in the engine's x and z, a
/// cell split when it would hold more leaves than one skinned mesh has bones. Pure: the render thread groups and
/// builds proxies with these functions, and the tests call the same ones off any thread.
/// </summary>
internal static class DoorShadows
{
    /// <summary>A cell's side, m: a night lamp's pools fill a few cells, so a lamp's shadow pass meets only the
    /// groups beside it, while one group still covers a street's doors with a few hundred triangles.</summary>
    internal const float CellMetres = 48f;

    /// <summary>The most bones one skinned mesh takes (ofg_skinned_mesh_add): a cell with more leaves is split.</summary>
    internal const int MaxBones = 255;

    /// <summary>A moving piece to group: its own number, and where it stood when it arrived.</summary>
    internal readonly record struct Mover(int Id, Vector3 At);

    /// <summary>Leaves that share a proxy: the cell, which split of it, and their ids in bone order.</summary>
    internal readonly record struct Chunk(int X, int Z, int Part, int[] Ids);

    /// <summary>The cell a position is in. Negative coordinates floor down, so no cell straddles zero.</summary>
    internal static (int X, int Z) Cell(Vector3 at)
        => ((int)MathF.Floor(at.X / CellMetres), (int)MathF.Floor(at.Z / CellMetres));

    /// <summary>
    /// The movers grouped: every mover in exactly one chunk, no chunk over <paramref name="maxBones"/>, and the same
    /// movers in the same chunks whatever order they are given in. A chunk never changes while its leaves move, since
    /// it is taken from the position each arrived at.
    /// </summary>
    internal static List<Chunk> Groups(IReadOnlyList<Mover> movers, int maxBones = MaxBones)
    {
        var by = new Dictionary<(int, int), List<Mover>>();
        foreach (var m in movers)
        {
            var cell = Cell(m.At);
            if (!by.TryGetValue(cell, out var list)) by[cell] = list = new List<Mover>();
            list.Add(m);
        }
        var cells = new List<(int, int)>(by.Keys);
        cells.Sort(static (a, b) => a.Item1 != b.Item1 ? a.Item1.CompareTo(b.Item1) : a.Item2.CompareTo(b.Item2));
        var chunks = new List<Chunk>(cells.Count);
        foreach (var cell in cells)
        {
            var list = by[cell];
            list.Sort(static (a, b) => a.Id.CompareTo(b.Id));
            for (int start = 0; start < list.Count; start += maxBones)
            {
                int count = Math.Min(maxBones, list.Count - start);
                var owners = new int[count];
                for (int i = 0; i < count; i++) owners[i] = list[start + i].Id;
                chunks.Add(new Chunk(cell.Item1, cell.Item2, start / maxBones, owners));
            }
        }
        return chunks;
    }

    /// <summary>One leaf as a group's proxy takes it: its piece, and where it stands when the proxy is made.</summary>
    internal readonly record struct Leaf(int Owner, GeometryPiece Piece, Vector3 Position, Quaternion Rotation);

    /// <summary>A group's joined shadow, and where each leaf's bone binds it.</summary>
    internal sealed class Proxy
    {
        public required WorldPicture.Flat Mesh;
        /// <summary>Which bone each leaf in the input list rides; -1 for a leaf with no opaque surface.</summary>
        public required int[] BoneOfLeaf;
        /// <summary>The inverse of each leaf's bind pose, by input index, which turns its bone's pose into its.</summary>
        public required Matrix4x4[] BindInverse;
        public int Bones => Mesh.BoneCount;
    }

    /// <summary>
    /// The leaves' opaque surfaces joined into one skinned mesh, each vertex weighted wholly to its own leaf's bone,
    /// or null when fewer than two leaves have anything opaque to cast: one leaf's own mesh already casts it. Glass
    /// and water cast no shadow and stay out (docs/GRAPHICS.md stage 9).
    /// </summary>
    internal static Proxy? Build(IReadOnlyList<Leaf> leaves)
    {
        var parts = new List<(WorldPicture.Flat Parts, Matrix4x4 Bind, Vector3 Centre, float Width)>();
        var boneOf = new int[leaves.Count];
        var bindInverse = new Matrix4x4[leaves.Count];
        Array.Fill(boneOf, -1);
        for (int i = 0; i < leaves.Count; i++)
        {
            var leaf = leaves[i];
            List<WorldPicture.Flat>? opaque = null;
            foreach (var p in WorldPicture.Flat.Of(leaf.Piece))
                if (p.Triangles > 0 && WorldPicture.Clearness(p.Material, p.Card) == WorldPicture.Seen.Opaque)
                    (opaque ??= new()).Add(p);
            if (opaque == null) continue;
            int bone = parts.Count;
            boneOf[i] = bone;
            bindInverse[i] = Matrix4x4.CreateTranslation(-leaf.Position)
                           * Matrix4x4.CreateFromQuaternion(Quaternion.Conjugate(leaf.Rotation));
            // The leaf's width is the longer of its own x and z: every point of a leaf lies within a width of its hinge,
            // which is half a width from its centre, and a slider slides it a width, so a box one and a half widths
            // round the bind centre holds every pose it can take, from whatever pose it was bound at.
            var size = leaf.Piece.BoundsMax - leaf.Piece.BoundsMin;
            float width = MathF.Max(size.X, size.Z);
            var bind = Matrix4x4.CreateFromQuaternion(leaf.Rotation) * Matrix4x4.CreateTranslation(leaf.Position);
            parts.Add((WorldPicture.Flat.Joined(opaque), bind, leaf.Position, width));
        }
        if (parts.Count < 2) return null;
        return new Proxy { Mesh = WorldPicture.Flat.SkinnedProxy(parts), BoneOfLeaf = boneOf, BindInverse = bindInverse };
    }
}
