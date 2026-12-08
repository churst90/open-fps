using System.Numerics;
using Arch.Core;
using OpenFPS.Acoustics;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;

namespace OpenFPS.Server.Systems;

/// <summary>
/// On a thing that has sunk to the bottom of some water: nobody can reach it, so E, G and the reach lists pass it by.
/// It is not on the wire; the client sees the item where it lies.
/// </summary>
public struct SubmergedComponent
{
    /// <summary>The water's surface it lies under, metres.</summary>
    public float SurfaceY;
}

/// <summary>
/// What a thrown or dropped thing does on meeting water (docs/OPEN_WORLD.md 7.8): its entry is a splash from its own
/// mass, cross-section and speed, through the one law a round's water entry already uses
/// (<see cref="BulletImpact"/>), and it goes on through the water under <see cref="Immersion"/>. This is what turns
/// an item into those two laws' inputs, and finds the water it met.
/// </summary>
public static class WaterEntry
{
    /// <summary>
    /// The item as the water sees it. The volume it displaces: a thing that is solid is its mass over its
    /// material's density (a stone's declared box is its bounds, not its stone), at most its box; a closed shell
    /// (a bottle, a can) displaces the cylinder of its outer size; a tube floods. Its cross-section is the mean
    /// projected area of its box (Cauchy: half its surface) reduced to the share of the box it fills, as a body
    /// within its bounds shows less than the box does.
    /// </summary>
    public static Immersion.Body BodyOf(ItemShape shape, float massKg, string material)
    {
        float a = MathF.Max(shape.Size.X, 0.01f), b = MathF.Max(shape.Size.Y, 0.01f), c = MathF.Max(shape.Size.Z, 0.01f);
        float box = a * b * c;
        float density = AcousticRegistry.GetProperties(material).DensityKgM3;
        if (!(density > 0f)) density = AcousticRegistry.GetProperties("Generic").DensityKgM3;
        float solid = massKg / density;
        float volume = shape.Kind == ItemShapeKind.Shell ? MathF.PI / 4f * box : MathF.Min(box, solid);
        volume = MathF.Max(volume, 1e-6f);
        float meanArea = 0.5f * (a * b + b * c + c * a);
        float area = meanArea * MathF.Pow(Math.Min(1f, volume / box), 2f / 3f);
        return new Immersion.Body(massKg, volume, area);
    }

    /// <summary>The diameter of the circle of the body's cross-section, metres: the "calibre" the entry law reads.</summary>
    public static float DiameterOf(in Immersion.Body body) => MathF.Sqrt(4f * body.AreaM2 / MathF.PI);

    /// <summary>The entry's key for the splash law, from the body, its speed and the water's material.</summary>
    public static BulletImpact.Hit HitOf(string water, in Immersion.Body body, float speed)
        => BulletImpact.Entering(water, speed, body.MassKg, DiameterOf(body));

    /// <summary>A body of standing water: the box its entity lays down, whose top is the surface and whose
    /// underside is the bottom (docs/AUTHORING.md: <c>water_surface</c>, a solid box of material Water).</summary>
    public readonly record struct Pool(Vector3 Centre, Quaternion Rotation, Vector3 Half)
    {
        public float SurfaceY => Centre.Y + Half.Y;
        public float BottomY => Centre.Y - Half.Y;

        /// <summary>The point in the box's own frame.</summary>
        public Vector3 Local(Vector3 p) => Vector3.Transform(p - Centre, Quaternion.Inverse(Rotation));

        /// <summary>Whether the point lies in the box, or within <paramref name="margin"/> of it.</summary>
        public bool Contains(Vector3 p, float margin)
        {
            var l = Local(p);
            return MathF.Abs(l.X) <= Half.X + margin && MathF.Abs(l.Y) <= Half.Y + margin && MathF.Abs(l.Z) <= Half.Z + margin;
        }

        /// <summary>The point kept within the box's sides, where it is not already under them, and whether it was moved.</summary>
        public Vector3 Within(Vector3 p, float inset, out bool moved)
        {
            var l = Local(p);
            float x = Math.Clamp(l.X, -Half.X + inset, Half.X - inset), z = Math.Clamp(l.Z, -Half.Z + inset, Half.Z - inset);
            moved = x != l.X || z != l.Z;
            return moved ? Centre + Vector3.Transform(new Vector3(x, l.Y, z), Rotation) : p;
        }
    }

    private static readonly QueryDescription Boxes = new QueryDescription().WithAll<Transform, ColliderComponent, MaterialComponent>();

    /// <summary>
    /// The water a point lies at the surface of: the nearest box of a liquid material (by the registry's strike
    /// kind, not by name) that holds it, within a hand's width. False when the point is on water that no entity
    /// lays down.
    /// </summary>
    public static bool TryFindPool(World world, Vector3 at, out Pool pool)
    {
        Pool? found = null;
        float bestY = float.MaxValue;
        world.Query(Boxes, (ref Transform t, ref ColliderComponent c, ref MaterialComponent m) =>
        {
            if (c.Shape != ColliderShape.Box || !c.IsSolid || BulletImpact.KindOf(m.Material) != StrikeKind.Water) return;
            var rotation = t.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : t.Rotation;
            var candidate = new Pool(t.Position, rotation, c.Size * 0.5f);
            if (!candidate.Contains(at, 0.1f)) return;
            // Of boxes stacked there, the one whose surface is nearest the point.
            float away = MathF.Abs(candidate.SurfaceY - at.Y);
            if (away < bestY) { bestY = away; found = candidate; }
        });
        pool = found ?? default;
        return found != null;
    }
}
