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
/// What an item becomes once it is let go (docs/PHYSICS_BOUNDARY.md 18.2 step 7, 18.11): its shape, mass and
/// material for a body, the speed a person throws it at, and the face a thing it struck presents to the impact
/// law. Nothing here knows a prefab by name: an item's own dimensions, or its mass and its material's density,
/// make the box, so a thing authored tomorrow falls like everything else.
/// </summary>
public static class DroppedThings
{
    /// <summary>An item no heavier than this can be thrown; the one carrying limit, because a person cannot
    /// throw what they cannot hold (HandsService.CarryCapacityKg).</summary>
    public const float ThrowCapacityKg = Core.HandsService.CarryCapacityKg;

    /// <summary>
    /// The mass a fixed thing (a tile, a door leaf) is taken as in the impact law. The law reads the struck mass
    /// only through the reduced mass, m1 m2 / (m1 + m2); a million kilograms is the planet to within 0.01 % of a
    /// 100 kg item, where 500 times the item's mass (the old scripted guess) was 0.2 % low for every item.
    /// </summary>
    public const float FixedMassKg = 1_000_000f;

    /// <summary>
    /// The face a mesh body (a tile's floor, a door leaf) is struck as. A contact gives a point, a normal and a
    /// material, but a mesh body carries no panel size; this is the 2 m by 2 m by 0.2 m slab the old scripted drop
    /// rang, kept only where no better figure exists.
    /// </summary>
    public const float FloorPanelWidthMetres = 2f, FloorPanelHeightMetres = 2f, FloorPanelThicknessMetres = 0.2f;

    /// <summary>The smallest side a density-made box may have, metres: a body with no thickness cannot be hit.</summary>
    public const float MinimumSideMetres = 0.02f;

    /// <summary>
    /// An item's body: a box of the dimensions it declares (its collider, when it has one), else its declared
    /// shape, else a cube of its declared mass at its material's density. Mass and material are what it carries for
    /// being carried and heard (ItemComponent, MaterialComponent). False for something that is not an item at all.
    /// </summary>
    public static bool TryBody(World world, Entity item, out Vector3 size, out float massKg, out string material)
    {
        if (!TryBody(world, item, out ItemShape shape, out massKg, out material)) { size = default; return false; }
        size = shape.Size;
        return true;
    }

    /// <summary>
    /// As <see cref="TryBody(World, Entity, out Vector3, out float, out string)"/>, with the shape the item rings
    /// as (docs/PHYSICS_BOUNDARY.md 18.12) rather than only its box. An item that declares nothing is the same
    /// cube it was before, as a <see cref="ItemShapeKind.Block"/>.
    /// </summary>
    public static bool TryBody(World world, Entity item, out ItemShape shape, out float massKg, out string material)
    {
        shape = default;
        massKg = 1f;
        material = "Generic";
        if (!world.Has<ItemComponent>(item)) return false;
        var itemComponent = world.Get<ItemComponent>(item);
        massKg = MathF.Max(0.01f, itemComponent.MassKg);
        material = world.Has<MaterialComponent>(item) ? world.Get<MaterialComponent>(item).Material ?? "Generic" : "Generic";

        if (world.Has<ColliderComponent>(item))
        {
            var declared = world.Get<ColliderComponent>(item).Size;
            if (declared.X > 0f && declared.Y > 0f && declared.Z > 0f)
            {
                shape = new ItemShape(ItemShapeKind.Block, declared);
                return true;
            }
        }

        var shapeSize = itemComponent.ShapeSize;
        if (itemComponent.ShapeKind != ItemShapeKind.Unspecified
            && shapeSize.X > 0f && shapeSize.Y > 0f && shapeSize.Z > 0f)
        {
            shape = new ItemShape(itemComponent.ShapeKind, shapeSize, MathF.Max(0f, itemComponent.ShapeWallMetres));
            return true;
        }

        // No dimensions of its own: a cube of its mass at its material's density. One rule for every item, not a
        // table of sizes by name; an item that declares a shape above is the exception its data asks for.
        float density = AcousticRegistry.GetProperties(material).DensityKgM3;
        if (!(density > 0f)) density = AcousticRegistry.GetProperties("Generic").DensityKgM3;
        float side = MathF.Max(MinimumSideMetres, MathF.Cbrt(massKg / density));
        shape = ItemShape.Cube(side);
        return true;
    }

    /// <summary>An item's shape without its body's mass and material, for callers that already have those.</summary>
    public static ItemShape ShapeOf(World world, Entity item)
        => TryBody(world, item, out ItemShape shape, out _, out _) ? shape : default;

    /// <summary>
    /// The speed a person releases a thrown object at, metres a second, by its mass: v = 11.0 m^-0.2.
    /// Rod Cross, "Physics of overarm throwing", American Journal of Physics 72(3), 305-312 (2004), threw 57 g to
    /// 3.4 kg and fitted v = k m^-n (his five throwers' n was 0.12 to 0.20 below 0.73 kg and 0.33 to 0.42 above;
    /// over 60 times the mass the speed fell by only 2.4). This one power law runs through his two measured ends:
    /// 19.45 m/s at 0.057 kg and 8.62 m/s at 3.4 kg, against his 19.5 and 8.5. Below 0.05 kg there is no
    /// measurement, so the lightest is held there; above 25 kg the item is too heavy to throw.
    /// </summary>
    public static float ThrowSpeed(float massKg)
        => 11.0f * MathF.Pow(Math.Clamp(massKg, 0.05f, ThrowCapacityKg), -0.2f);

    /// <summary>Whether a person can throw this much, by the one carrying limit in words: too heavy says so.</summary>
    public static bool CanThrow(float massKg) => massKg <= ThrowCapacityKg;

    /// <summary>
    /// The face a box presents to a blow: the largest of its three dimensions is the width, the middle the height
    /// and the smallest the thickness (a panel's thickness is what sets its note). A contact gives the point and
    /// the normal, not which face was met, so the box's own proportions are the best a body can offer.
    /// </summary>
    public static (float Width, float Height, float Thickness) Face(Vector3 size)
    {
        float a = MathF.Abs(size.X), b = MathF.Abs(size.Y), c = MathF.Abs(size.Z);
        float width = MathF.Max(a, MathF.Max(b, c));
        float thickness = MathF.Min(a, MathF.Min(b, c));
        float height = a + b + c - width - thickness;
        return (MathF.Max(0.01f, width), MathF.Max(0.01f, height), MathF.Max(0.01f, thickness));
    }

    /// <summary>
    /// One contact's impact through the drop law (ImpactAcoustics.Dropped): the moving body is the hitter, the
    /// other the struck thing, at the contact's point and closing speed, both materials from the contact, and
    /// both shapes: the hitter rings free by its own, the struck thing by the face it presents. A fixed thing has
    /// its ring held by its mounting (a shorter ring), a loose one rings free. Empty below the law's own threshold
    /// of hearing (<see cref="ImpactAcoustics.MinimumSpeed"/>), which is also its own level floor: a scuff is not
    /// an event.
    /// </summary>
    public static List<TransientSound> Impact(ContactEvent contact, float hitterMassKg, float struckMassKg,
                                              ItemShape hitterShape, ItemShape struckShape, bool struckFixed,
                                              float gravity = Earth.StandardGravity)
    {
        if (contact.ClosingSpeed < ImpactAcoustics.MinimumSpeed) return new List<TransientSound>();
        var hitter = AcousticRegistry.GetProperties(contact.Surface);
        var struck = AcousticRegistry.GetProperties(contact.OtherSurface);
        var face = Face(struckShape.Size);
        return ImpactAcoustics.Dropped(hitter, struck, hitterShape, contact.Point, contact.ClosingSpeed,
                                       hitterMassKg, struckMassKg, face.Width, face.Height, face.Thickness, struckFixed, gravity);
    }

    /// <summary>OPENFPS_DROP_INTIME=1 hears landings on a built floor solved in time (18.22). Off until its level is
    /// settled by ear and its render fits the strike's wait: in-time landings are 15 to 40 dB over the approved
    /// half-sine ones, and a landing on carpet renders in up to 0.8 s against OneOffSounds' 0.4 s.</summary>
    public static readonly bool InTime = System.Environment.GetEnvironmentVariable("OPENFPS_DROP_INTIME") == "1";

    /// <summary>A contact whose normal is this near upright is a landing on a floor; a steeper face is a wall.</summary>
    public const float FloorNormalY = 0.7f;

    /// <summary>
    /// A thing landing on the world's own floor (docs/PHYSICS_BOUNDARY.md 18.22): the floor as built under the
    /// contact, struck in time by the thing (Drops), as one sound the client renders from its key. Where the floor
    /// is the ground itself, a heap of soft things, a wall or not found, or without OPENFPS_DROP_INTIME=1, it is the
    /// half-sine law's sounds, which also give the landing its level until the render is back.
    /// </summary>
    public static List<TransientSound> Landing(TriangleWorld? triangles, int except, Vector3 point, Vector3 normal,
                                               string itemMaterial, ItemShape itemShape, float itemKg, float speed,
                                               float gravity, List<TransientSound> halfSine)
    {
        if (!InTime || triangles == null || halfSine.Count == 0 || MathF.Abs(normal.Y) < FloorNormalY) return halfSine;
        var layers = FloorUnder(triangles, point, except);
        if (!Drops.TryFloor(layers, out var floor, out string face, out float faceMetres, out string? under, out bool onGround))
            return halfSine;
        var drop = new Drop(floor, face, faceMetres, under, onGround, itemMaterial, itemShape, itemKg, speed, gravity,
                            ImpactAcoustics.SeedFor(point, speed) & 3);
        float level = float.MinValue;
        foreach (var s in halfSine) level = MathF.Max(level, s.LevelDb);
        return new List<TransientSound>
        {
            new TransientSound
            {
                Character = SoundCharacter.Knock,
                Position = point,
                // What the client's render of the key puts it at (OneOffSounds.AtOwnLevel); the half-sine law's
                // loudest part is the starting figure for anything that reads the level before the render is back.
                LevelDb = level,
                Hz = 200f, DecaySeconds = 0.5f, Noisiness = 1f,
                SynthKey = Drops.Key(drop),
            },
        };
    }

    [ThreadStatic] private static List<GeometryCrossing>? _crossings;

    /// <summary>
    /// The layers straight down under a landing, top first, as the geometry has them: each solid the way down meets
    /// within <see cref="Drops.FloorDepthMetres"/>, its material, box, the way down in its own frame, how thick the
    /// way down finds it and its build. A gap wider than <see cref="Drops.TouchingMetres"/> ends the floor (the
    /// floor under a table is not the table). The thing itself (<paramref name="except"/>) is not a layer.
    /// </summary>
    public static List<FloorLayer> FloorUnder(TriangleWorld triangles, Vector3 point, int except)
    {
        var layers = new List<FloorLayer>(4);
        var crossings = _crossings ??= new List<GeometryCrossing>(16);
        var from = point + Vector3.UnitY * Drops.TouchingMetres;
        var filter = new ExceptOwners(except);
        float depth = Drops.FloorDepthMetres + Drops.TouchingMetres;
        triangles.All(from, -Vector3.UnitY, depth, GeometryLayers.Physical, ref filter, crossings);
        float last = 0f;
        for (int i = 0; i < crossings.Count; i++)
        {
            var c = crossings[i];
            if (!c.Front) continue;
            // The first layer is the one the thing touched (the way down starts a touch above it); each after it
            // lies on the one before.
            if (c.T - last > (layers.Count == 0 ? 2f : 1f) * Drops.TouchingMetres) break;
            float exit = depth;
            for (int j = i + 1; j < crossings.Count; j++)
                if (!crossings[j].Front && crossings[j].Solid == c.Solid) { exit = crossings[j].T; break; }
            ref readonly var surface = ref triangles.SurfaceOf(c.Solid);
            var (_, size, rotation) = triangles.BoxOf(c.Solid);
            var down = Vector3.Transform(-Vector3.UnitY, Quaternion.Inverse(rotation));
            bool ground = triangles.IsTerrain(c.Solid);
            layers.Add(new FloorLayer(string.IsNullOrEmpty(surface.Material) ? "Generic" : surface.Material, size, down,
                                      MathF.Max(0.001f, exit - c.T), surface.Construction.Build.LeafMetres,
                                      surface.Construction.Build.StudSpacingMetres, ground));
            if (ground) break;
            last = exit;
            // The next layer starts where this one ends; skip the crossings inside it.
            while (i + 1 < crossings.Count && crossings[i + 1].T < exit) i++;
        }
        return layers;
    }

    /// <summary>
    /// A landing as the fracture rule reads it (OpenFPS.Physics.BrittleFracture): the wall that bends is a hollow
    /// thing's own (worked out from its mass and outer size when it declares none), else its smallest side; the span
    /// of wall round the point it lands on is half its middle side; the part that meets the floor is the shape's own;
    /// it turns end over end about its longest side.
    /// </summary>
    public static BrittleLanding Landing(ItemShape shape, float massKg, float closingSpeed, string material)
    {
        var (length, middle, smallest) = Face(shape.Size);
        float wall = smallest;
        if (shape.Kind is ItemShapeKind.Shell or ItemShapeKind.Tube or ItemShapeKind.Box)
        {
            wall = shape.WallMetres;
            if (!(wall > 0f))
            {
                // No wall declared: the glass a mass this heavy makes over the outer surface.
                float density = MathF.Max(1f, AcousticRegistry.GetProperties(material).DensityKgM3);
                float surface = shape.Kind == ItemShapeKind.Box
                    ? 2f * (length * middle + length * smallest + middle * smallest)
                    : MathF.PI * middle * length;
                wall = Math.Clamp(massKg / (density * surface), 0.0005f, 0.5f * smallest);
            }
        }
        return new BrittleLanding(massKg, wall, 0.5f * middle, shape.ContactRadiusMetres, closingSpeed, length);
    }

    /// <summary>
    /// A glass vessel breaking where it landed: one sound, keyed for <see cref="GlassFracture"/> to simulate on the
    /// client from its size, wall, mass, speed and the floor (its crack, its pieces' rings, their bounces and slides).
    /// </summary>
    public static List<TransientSound> Broke(ContactEvent contact, ItemShape shape, float massKg, string material, int seed)
    {
        var (length, middle, _) = Face(shape.Size);
        float wall = Landing(shape, massKg, contact.ClosingSpeed, material).WallMetres;
        var spec = new GlassFracture.Spec(GlassFracture.Part.Vessel, GlassType.Annealed, length, middle, wall, massKg,
                                          contact.ClosingSpeed, 1, contact.SlipSpeed, contact.OtherSurface, seed);
        return new List<TransientSound>
        {
            new()
            {
                Character = SoundCharacter.Knock, Position = contact.Point, LevelDb = GlassFracture.DeclaredDb(spec),
                Hz = 4000f, DecaySeconds = 1f, Noisiness = 0.8f, SynthKey = GlassFracture.Key(spec),
            },
        };
    }
}
