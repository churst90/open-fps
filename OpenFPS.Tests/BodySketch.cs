using System.Numerics;
using OpenFPS.Graphics;

namespace OpenFPS.Tests;

/// <summary>
/// Bodies drawn front and side by a plain z-buffer, flat-lit, without Filament: enough to see a shape by.
/// </summary>
internal static class BodySketch
{
    private static readonly Vector3[] Colours =
    {
        new(0.80f, 0.60f, 0.50f), new(0.35f, 0.45f, 0.70f), new(0.30f, 0.30f, 0.35f), new(0.25f, 0.15f, 0.10f), new(0.2f, 0.1f, 0.05f),
    };

    /// <summary>Each shape front and side, in a row, at <paramref name="pixelsPerMetre"/>.</summary>
    public static void Save(string path, IReadOnlyList<(Geometry.MeshAsset Shape, Vector3[] Normals)> bodies, int pixelsPerMetre = 220)
    {
        int cell = (int)(0.9f * pixelsPerMetre), height = (int)(2.1f * pixelsPerMetre);
        int width = cell * 2 * bodies.Count;
        var rgba = new byte[width * height * 4];
        var depth = new float[width * height];
        for (int i = 0; i < rgba.Length; i += 4) { rgba[i] = rgba[i + 1] = rgba[i + 2] = 235; rgba[i + 3] = 255; }
        Array.Fill(depth, float.MinValue);
        for (int b = 0; b < bodies.Count; b++)
        {
            // Front: seen from +z, the body's left on the picture's right. Side: seen from its left (+x), facing right.
            Draw(bodies[b], cell * 2 * b + cell / 2, p => (-p.X, p.Z), n => n.Z);
            Draw(bodies[b], cell * 2 * b + cell + cell / 2, p => (p.Z, p.X), n => n.X);
        }
        Png.Save(path, rgba, width, height);

        void Draw((Geometry.MeshAsset Shape, Vector3[] Normals) body, int centre, Func<Vector3, (float X, float Toward)> view,
                  Func<Vector3, float> facing)
        {
            var v = body.Shape.Vertices;
            var idx = body.Shape.Indices;
            for (int t = 0; t < idx.Length / 3; t++)
            {
                int i0 = idx[t * 3], i1 = idx[t * 3 + 1], i2 = idx[t * 3 + 2];
                var (x0, z0) = view(v[i0]); var (x1, z1) = view(v[i1]); var (x2, z2) = view(v[i2]);
                float sx0 = centre + x0 * pixelsPerMetre, sx1 = centre + x1 * pixelsPerMetre, sx2 = centre + x2 * pixelsPerMetre;
                float sy0 = height - 10 - v[i0].Y * pixelsPerMetre, sy1 = height - 10 - v[i1].Y * pixelsPerMetre, sy2 = height - 10 - v[i2].Y * pixelsPerMetre;
                float area = (sx1 - sx0) * (sy2 - sy0) - (sx2 - sx0) * (sy1 - sy0);
                if (MathF.Abs(area) < 1e-6f) continue;
                int lx = Math.Max(0, (int)MathF.Floor(MathF.Min(sx0, MathF.Min(sx1, sx2))));
                int hx = Math.Min(width - 1, (int)MathF.Ceiling(MathF.Max(sx0, MathF.Max(sx1, sx2))));
                int ly = Math.Max(0, (int)MathF.Floor(MathF.Min(sy0, MathF.Min(sy1, sy2))));
                int hy = Math.Min(height - 1, (int)MathF.Ceiling(MathF.Max(sy0, MathF.Max(sy1, sy2))));
                var colour = Colours[Math.Min(body.Shape.TriangleSurface[t], Colours.Length - 1)];
                for (int y = ly; y <= hy; y++)
                    for (int x = lx; x <= hx; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w0 = ((sx1 - px) * (sy2 - py) - (sx2 - px) * (sy1 - py)) / area;
                        float w1 = ((sx2 - px) * (sy0 - py) - (sx0 - px) * (sy2 - py)) / area;
                        float w2 = 1f - w0 - w1;
                        if (w0 < 0f || w1 < 0f || w2 < 0f) continue;
                        float z = w0 * z0 + w1 * z1 + w2 * z2;
                        int at = y * width + x;
                        if (z <= depth[at]) continue;
                        depth[at] = z;
                        var n = Vector3.Normalize(body.Normals[i0] * w0 + body.Normals[i1] * w1 + body.Normals[i2] * w2);
                        float light = 0.3f + 0.7f * MathF.Max(0f, 0.8f * facing(n) + 0.45f * n.Y);
                        var c = colour * light * 255f;
                        rgba[at * 4] = (byte)Math.Clamp(c.X, 0f, 255f);
                        rgba[at * 4 + 1] = (byte)Math.Clamp(c.Y, 0f, 255f);
                        rgba[at * 4 + 2] = (byte)Math.Clamp(c.Z, 0f, 255f);
                    }
            }
        }
    }
}
