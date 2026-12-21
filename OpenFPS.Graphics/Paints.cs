using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>One paint: its colour (linear), the roughness and metalness of its base under the clear coat (a metallic
/// or pearl paint's flakes reflect as a rough metal), and its share of new cars. A finish printed with a pattern, as
/// a woodgrain film is, names the material whose texture set it is drawn with, at its colour and roughness.</summary>
public readonly record struct Paint(string Name, Vector3 Color, float Roughness, float Metallic, float Share,
                                    string? Surface = null);

/// <summary>One coat of a livery: a paint and the surfaces it covers, a bit for each surface index.</summary>
public readonly record struct Coat(Paint Paint, uint Surfaces);

/// <summary>
/// The paint a car is drawn in (docs/GRAPHICS.md 7.2, step 6): picked by the vehicle's id from the shares of new
/// cars' colours in North America, so every client draws the same car the same colour and nothing goes on the wire.
/// The shares are Axalta's Global Automotive 2022 Color Popularity Report (North America): white 30 (18 solid, 12
/// pearl), gray 20, black 19 (8 solid, 11 effect), blue 11, silver 9, red 7, brown and beige 2, green 1, yellow and
/// gold under 1; its 1 per cent of others is left out and the rest scaled to the whole. The colours are this
/// table's choice for each family, not measured: a family is a range, and the report gives no reflectances. They are
/// the deep, muted tones most cars are sold in (Cody, 2026-12-10: "generally darker, not vivid"), the metallics'
/// flakes giving them their sheen. Every
/// paint has the same clear coat, a smooth lacquer of index 1.5 (physicallybased.info's car paint, roughness 0).
/// </summary>
public static class Paints
{
    /// <summary>The clear coat's roughness: physicallybased.info gives car paint 0, a mirror; Filament holds it to
    /// its least.</summary>
    public const float ClearCoatRoughness = 0f;

    public static readonly IReadOnlyList<Paint> All = new Paint[]
    {
        new("solid white", new(0.75f, 0.75f, 0.72f), 0.40f, 0f, 18f),
        new("pearl white", new(0.72f, 0.71f, 0.66f), 0.35f, 0.3f, 12f),
        new("gray", new(0.16f, 0.165f, 0.17f), 0.35f, 0.7f, 20f),
        new("solid black", new(0.012f, 0.012f, 0.012f), 0.40f, 0f, 8f),
        new("effect black", new(0.022f, 0.022f, 0.026f), 0.35f, 0.6f, 11f),
        new("blue", new(0.012f, 0.035f, 0.13f), 0.30f, 0.6f, 11f),
        new("silver", new(0.50f, 0.51f, 0.52f), 0.30f, 0.9f, 9f),
        new("red", new(0.22f, 0.012f, 0.012f), 0.40f, 0.3f, 7f),
        new("brown", new(0.07f, 0.035f, 0.018f), 0.35f, 0.5f, 1f),
        new("beige", new(0.38f, 0.32f, 0.22f), 0.40f, 0.3f, 1f),
        new("green", new(0.015f, 0.06f, 0.03f), 0.35f, 0.5f, 1f),
        new("yellow and gold", new(0.35f, 0.25f, 0.08f), 0.35f, 0.7f, 0.5f),
    };

    private static readonly float Total = All.Sum(p => p.Share);

    /// <summary>The faces of a body shell that are painted: its panels, doors and roof; not its glass or underside.
    /// A bit for each <see cref="BodyFace"/>, by its number.</summary>
    public const uint BodyFaces = (1u << (int)BodyFace.Panel) | (1u << (int)BodyFace.Door) | (1u << (int)BodyFace.Roof);

    /// <summary>The paint of the vehicle with entity id <paramref name="id"/>: the same on every client and every
    /// run, the paints taken in their shares over many ids.</summary>
    public static Paint Of(int id)
    {
        float at = Unit(id) * Total;
        foreach (var p in All)
        {
            if (at < p.Share) return p;
            at -= p.Share;
        }
        return All[^1];
    }

    /// <summary>An id spread over [0, 1) by a fixed mix (SplitMix64's finaliser): string.GetHashCode differs between runs.</summary>
    internal static float Unit(int id)
    {
        ulong z = (ulong)(uint)id + 0x9E3779B97F4A7C15UL;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        z ^= z >> 31;
        return (float)((z >> 40) / (double)(1UL << 24));
    }
}
