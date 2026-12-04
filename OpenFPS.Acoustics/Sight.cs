using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Acoustics;

/// <summary>
/// Whether a person can see a point: a line of sight through the world's solids, glass and open doorways
/// letting it through, walls, closed doors and vehicles' bodies not; a field of view; and a range past
/// which a person is too small to make out. One per world, read-only over it, like <see cref="Hearing"/>.
/// Light and fog are not in the world yet: <see cref="Light"/> is the one place they will gate it.
/// </summary>
public sealed class Sight
{
    /// <summary>
    /// About 200 degrees across, the binocular field of both eyes: 60 degrees of overlap either side of
    /// straight ahead and about 100 degrees of peripheral field each side (Spector, "Visual Fields", in
    /// Clinical Methods, 3rd ed., 1990; Strasburger, Rentschler and Jüttner, "Peripheral vision and
    /// pattern recognition", Journal of Vision 11(5):13, 2011).
    /// </summary>
    public const float FieldOfViewDegrees = 200f;

    /// <summary>
    /// A person a kilometre away is 5.8 arcminutes tall if they are 1.7 m: still above the eye's one
    /// arcminute (20/20 Snellen acuity, ANSI Z80.1), but a speck, not somebody one can make out. Past this
    /// the sight fails whatever the air.
    /// </summary>
    public const float RangeMetres = 1000f;

    private readonly IAcousticWorld _world;

    public Sight(IAcousticWorld world) => _world = world;

    /// <summary>
    /// The light and fog test, 0 blind to 1 clear. They are not in the world yet, so it is always clear;
    /// this is the one place they go when the world has weather, night and lamps.
    /// </summary>
    public Func<Vector3, Vector3, float> Light { get; set; } = static (_, _) => 1f;

    /// <summary>
    /// Whether a person at <paramref name="eye"/>, facing <paramref name="facing"/>, can see
    /// <paramref name="point"/>. Facing is taken level: the field of view is the horizontal one the two
    /// eyes give.
    /// </summary>
    public bool CanSee(Vector3 eye, Vector3 facing, Vector3 point)
    {
        Vector3 to = point - eye;
        float distance = to.Length();
        if (distance < 1e-3f || distance > RangeMetres) return false;
        Vector3 flat = new(to.X, 0f, to.Z);
        Vector3 face = new(facing.X, 0f, facing.Z);
        if (flat.LengthSquared() > 1e-6f && face.LengthSquared() > 1e-6f
            && Vector3.Dot(Vector3.Normalize(flat), Vector3.Normalize(face)) < MathF.Cos(FieldOfViewDegrees * 0.5f * MathF.PI / 180f))
            return false;
        if (Light(eye, point) <= 0f) return false;

        Vector3 direction = to / distance;
        Vector3 middle = eye + to * 0.5f;
        var candidates = new List<AcousticBody>(32);
        _world.Near(middle, distance * 0.5f + 32f, staticOnly: false, candidates);
        var unindexed = new List<AcousticBody>(8);
        _world.Unindexed(staticOnly: false, unindexed);
        candidates.AddRange(unindexed);
        foreach (var body in candidates)
        {
            if (!body.Solid || body.Shape != ColliderShape.Box) continue;
            var size = body.Size;
            if (size.X <= 0f || size.Y <= 0f || size.Z <= 0f) continue;
            // Glass is what a shop window is for: a person sees through it, sound crossing it pays its loss.
            if (AcousticRegistry.IsGlass(body.Material)) continue;
            if (!GeometryUtils.RayHitsOBB(eye, direction, distance, body.Position, size, body.Rotation, out float t, out _)) continue;
            if (t > 0.01f && t < distance - 0.01f) return false;
        }
        return true;
    }
}
