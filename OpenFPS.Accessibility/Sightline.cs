using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Common;
using OpenFPS.Physics;

namespace OpenFPS.Client.Core;

/// <summary>
/// What is in front of you, and what is merely the ground: one answer for P (look ahead), the turn
/// narration and the bump when you walk into something. It reads the scene view
/// (<see cref="IAcousticWorld"/>) — the wings' world — and nothing of the game's snapshots
/// (stage 9, docs/ENGINE_PACKAGES.md).
///
/// <para>The ground is never named: Z says where you stand, and "Concrete Floor" on every look down
/// buries the name that matters. Ground is decided from geometry, not names (those are the author's and
/// the generator's to change): a slab no taller than it is wide whose top is within a step of your feet,
/// or a thin one whose top is below your eyes. A wall is taller than it is thick; a car, a sofa and a
/// parapet stand above a step.</para>
/// </summary>
public static class Sightline
{
    /// <summary>How far ahead the turn narration looks.</summary>
    public const float NarrationRange = 20f;

    /// <summary>A slab this thin or thinner, with its top below your eyes, is a floor or a tread.</summary>
    public const float FloorThickness = 0.35f;

    /// <summary>What a ray stopped at, and how far away.</summary>
    public readonly record struct Sighting(AcousticBody Body, float Distance)
    {
        public string Name => NameOf(Body);
    }

    /// <summary>The axis-aligned box round a body's collider, in the world.</summary>
    public static (Vector3 Min, Vector3 Max) WorldBounds(in AcousticBody body)
    {
        var half = body.Size * 0.5f;
        var r = Matrix4x4.CreateFromQuaternion(body.Rotation);
        var ext = new Vector3(
            MathF.Abs(r.M11) * half.X + MathF.Abs(r.M21) * half.Y + MathF.Abs(r.M31) * half.Z,
            MathF.Abs(r.M12) * half.X + MathF.Abs(r.M22) * half.Y + MathF.Abs(r.M32) * half.Z,
            MathF.Abs(r.M13) * half.X + MathF.Abs(r.M23) * half.Y + MathF.Abs(r.M33) * half.Z);
        var c = body.Position;
        return (c - ext, c + ext);
    }

    /// <summary>Whether this is ground to a body with feet at <paramref name="feetY"/> and eyes at
    /// <paramref name="eyeY"/>. See the class summary.</summary>
    public static bool IsGround(in AcousticBody body, float feetY, float eyeY)
    {
        var (min, max) = WorldBounds(body);
        float height = max.Y - min.Y;
        float span = MathF.Min(max.X - min.X, max.Z - min.Z);
        if (height > span) return false;                       // taller than it is wide: a wall, a post
        if (max.Y <= feetY + BodyConstants.StepHeight + 0.05f) return true;   // underfoot, a kerb, a step
        return height <= FloorThickness && max.Y < eyeY;       // a floor or tread you look down at
    }

    /// <summary>A top this deep or deeper, both ways, is one a foot can stand on: a tread is 28 cm.</summary>
    public const float StandableDepth = 0.25f;
    /// <summary>A ray passing this close under a standable top has met a step's nose, not a wall.</summary>
    public const float NoseMetres = 0.25f;

    /// <summary>
    /// Whether a ray that met this box at <paramref name="hitY"/> met ground: the box is ground
    /// (<see cref="IsGround"/>), or the ray clipped the nose of a top you could stand on. A flight of
    /// stairs is built of columns, walls to <see cref="IsGround"/>, and a level look meets a tread a few
    /// steps up just under its top; this keeps them from being named as you turn. A wall's top is too
    /// thin to stand on, so grazing it is still meeting a wall.
    /// </summary>
    public static bool IsGroundAt(in AcousticBody body, float hitY, float feetY, float eyeY)
    {
        if (IsGround(body, feetY, eyeY)) return true;
        var (min, max) = WorldBounds(body);
        bool standable = MathF.Min(max.X - min.X, max.Z - min.Z) >= StandableDepth;
        return standable && max.Y - hitY <= NoseMetres && max.Y <= eyeY + NoseMetres;
    }

    /// <summary>What a thing is called: its name, or failing that what it is made of. A named NPC (a
    /// vehicle, a passer-by) is called by what it is (<see cref="KindOf"/>).</summary>
    public static string NameOf(in AcousticBody body)
    {
        string name = body.Name ?? "";
        if (body.Kind == BodyKind.Npc && !string.IsNullOrWhiteSpace(name)) return KindOf(body);
        if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
        if (IsPerson(body)) return "someone";
        string material = body.Material ?? "";
        if (!string.IsNullOrEmpty(material) && material is not ("Generic" or "None"))
            return $"something {material.ToLowerInvariant()}";
        return "something";
    }

    /// <summary>A player, or a person in the street: somebody, not something (<see cref="SightKinds.Classify"/>).</summary>
    public static bool IsPerson(in AcousticBody body)
        => SightKinds.Classify(body) is SightKind.Person or SightKind.Player;

    /// <summary>
    /// What a moving thing is: a player by their name; anything else by its name up to the first comma,
    /// without the map's number ("Hatchback 1" a hatchback, "Pedestrian, Main Street, west side 14" a
    /// pedestrian).
    /// </summary>
    public static string KindOf(in AcousticBody body)
    {
        string name = (body.Name ?? "").Trim();
        if (name.Length == 0) return "something";
        if (body.Kind == BodyKind.Player) return name;
        int comma = name.IndexOf(',');
        if (comma > 0) name = name[..comma].TrimEnd();
        int end = name.Length;
        while (end > 0 && char.IsDigit(name[end - 1])) end--;
        if (end > 0 && end < name.Length && name[end - 1] == ' ') name = name[..(end - 1)].TrimEnd();
        return name.Length == 0 ? "something" : name;
    }

    /// <summary>A person or a vehicle faster than <see cref="MovingMetresPerSecond"/>. The sight line
    /// can look through these: one crossing in front is said as passing (<see cref="PassingWatch"/>),
    /// not as what is ahead.</summary>
    public static bool IsOnTheMove(in AcousticBody body)
        => body.Kind is BodyKind.Npc or BodyKind.Player
           && body.Velocity.X * body.Velocity.X + body.Velocity.Z * body.Velocity.Z > MovingMetresPerSecond * MovingMetresPerSecond;

    /// <summary>Slower than a stroll is standing: half a metre a second.</summary>
    public const float MovingMetresPerSecond = 0.5f;

    /// <summary>Whether a ray should stop at this at all: things you can walk into, and things the
    /// server says are worth naming (items, people, beacons). Region volumes, portals and your own body
    /// are looked straight through.</summary>
    public static bool Stops(in AcousticBody body, int ownEntityId)
        => body.Id != ownEntityId && (body.Solid || body.Announce);

    /// <summary>
    /// The nearest first non-ground hit along the rays; null when they meet nothing within
    /// <paramref name="range"/> or meet the ground first (a floor hides what is under it and is not
    /// itself an answer).
    /// </summary>
    public static Sighting? Ahead(IAcousticWorld world, ReadOnlySpan<Vector3> origins, Vector3 dir,
                                  float range, float feetY, float eyeY, int ownEntityId, bool throughMoving = false,
                                  bool throughGlass = false)
    {
        if (dir.LengthSquared() < 1e-8f) return null;
        dir = Vector3.Normalize(dir);
        Sighting? best = null;
        // Glass is looked through when asked: the audio camera's P says what is beyond a window.
        Func<AcousticBody, bool> stops = throughMoving
            ? b => Stops(b, ownEntityId) && !IsOnTheMove(b) && !(throughGlass && OpenFPS.Materials.AcousticRegistry.IsGlass(b.Material))
            : b => Stops(b, ownEntityId) && !(throughGlass && OpenFPS.Materials.AcousticRegistry.IsGlass(b.Material));
        foreach (var origin in origins)
        {
            if (!SightRays.RaycastSingle(world, origin, dir, range, stops, out var hit, out float dist)) continue;
            if (IsGroundAt(hit, origin.Y + dir.Y * dist, feetY, eyeY)) continue;
            if (best == null || dist < best.Value.Distance) best = new Sighting(hit, dist);
        }
        return best;
    }

    /// <summary>What the turn narration looks along: level, the way you face, at knee, chest and eye
    /// height, so a bench or a low wall is found as well as a wall at head height.</summary>
    public static Sighting? AheadLevel(IAcousticWorld world, Vector3 feet, float yaw, float eyeHeight, int ownEntityId,
                                       bool throughMoving = false)
    {
        Vector3 forward = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromYawPitchRoll(yaw, 0f, 0f));
        Span<Vector3> origins = stackalloc Vector3[]
        {
            feet + new Vector3(0, 0.5f, 0),
            feet + new Vector3(0, 1.1f, 0),
            feet + new Vector3(0, eyeHeight, 0),
        };
        return Ahead(world, origins, forward, NarrationRange, feet.Y, feet.Y + eyeHeight, ownEntityId, throughMoving);
    }

    /// <summary>"8 metres", "1 metre", "0.6 metres" in Metric; feet and miles in US. Whole metres past
    /// one, tenths under it (see <see cref="UnitWords.Distance"/>).</summary>
    public static string SpokenDistance(float metres, UnitSystem units = UnitSystem.Metric)
        => UnitWords.Distance(metres, units);

    /// <summary>The line the turn narration says: the thing and how far, or which way is open.</summary>
    public static string NarrationLine(Sighting? seen, string cardinal, UnitSystem units = UnitSystem.Metric)
        => seen is { } s ? $"{s.Name}, {SpokenDistance(s.Distance, units)}" : $"Open, {cardinal}";
}
