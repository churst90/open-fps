using System.Numerics;

namespace OpenFPS.Materials;

/// <summary>
/// How a material looks: the light card beside its acoustic one (docs/GRAPHICS.md section 5). Base colour is the
/// measured albedo in linear sRGB, roughness and metalness are the physically based model's, and a material light
/// passes through has its transmission and index of refraction.
/// </summary>
/// <param name="Color">Albedo in linear sRGB, 0..1 a channel (a metal's is its reflectance at normal incidence).</param>
/// <param name="Roughness">0 for a mirror, 1 for chalk.</param>
/// <param name="Metallic">1 for a bare metal, 0 for anything else.</param>
/// <param name="Transmission">How much light passes through a thin sheet, 0 for opaque.</param>
/// <param name="Ior">Index of refraction, for what light passes through and for a dielectric's sheen.</param>
/// <param name="Measured">The colour comes from a measurement; false for an estimate waiting for one.</param>
/// <param name="Source">Where the figures come from.</param>
public readonly record struct LightCard(Vector3 Color, float Roughness, float Metallic, float Transmission, float Ior,
                                       bool Measured, string Source)
{
    /// <summary>Nothing to draw: a material that is only a boundary ("None").</summary>
    public bool Invisible => Source == LightCards.InvisibleSource;
}

/// <summary>
/// The light card of every material in <see cref="AcousticRegistry"/>. A test keeps the two tables in step, so a new
/// material cannot arrive without one. Measured colours come first from physicallybased.info (CC0, its own
/// sources named there), whose colours are linear sRGB; an estimate says so and is counted, to be replaced
/// when a measurement is found (memory "no-money-for-papers": free sources only).
/// </summary>
public static class LightCards
{
    internal const string InvisibleSource = "a boundary, never drawn";
    private const string PB = "physicallybased.info";

    private static LightCard M(float r, float g, float b, float rough, string source, float metal = 0f, float through = 0f, float ior = 1.5f)
        => new(new Vector3(r, g, b), rough, metal, through, ior, true, source);

    private static LightCard E(float r, float g, float b, float rough, string why, float metal = 0f)
        => new(new Vector3(r, g, b), rough, metal, 0f, 1.5f, false, "estimate: " + why);

    // Roughness is not measured by the sources the colours come from: physicallybased.info gives 0 for any polished
    // or clean surface. A built surface's roughness is set by its finish, which each line states; stage 4's
    // scanned texture sets bring measured roughness maps.
    private static readonly Dictionary<string, LightCard> Cards = new(StringComparer.OrdinalIgnoreCase)
    {
        ["None"] = new(Vector3.Zero, 1f, 0f, 1f, 1f, true, InvisibleSource),
        ["Generic"] = E(0.5f, 0.5f, 0.5f, 0.5f, "Generic is a plastic of no colour in particular"),

        // Metals: reflectance at normal incidence from refractive indices (refractiveindex.info, via PB).
        ["Metal"] = M(0.530f, 0.513f, 0.494f, 0.5f, PB + " Iron; mild steel unpolished", metal: 1f),
        ["SheetMetal"] = M(0.530f, 0.513f, 0.494f, 0.4f, PB + " Iron; rolled sheet", metal: 1f),
        ["CastIron"] = M(0.530f, 0.513f, 0.494f, 0.7f, PB + " Iron; as cast", metal: 1f),
        ["Fence"] = M(0.808f, 0.844f, 0.865f, 0.6f, PB + " Zinc; galvanised steel panels", metal: 1f),
        ["Aluminium"] = M(0.916f, 0.923f, 0.924f, 0.4f, PB + " Aluminum; mill finish", metal: 1f),
        ["StainlessSteel"] = M(0.669f, 0.639f, 0.598f, 0.3f, PB + " Stainless Steel; brushed", metal: 1f),
        ["Copper"] = M(0.932f, 0.623f, 0.522f, 0.35f, PB + " Copper", metal: 1f),
        ["Brass"] = M(0.910f, 0.778f, 0.423f, 0.3f, PB + " Brass", metal: 1f),
        ["Bronze"] = E(0.90f, 0.66f, 0.45f, 0.35f, "between PB's Copper and Brass, the two it is nearest", metal: 1f),
        ["Lead"] = M(0.626f, 0.640f, 0.693f, 0.6f, PB + " Lead", metal: 1f),
        ["Titanium"] = M(0.441f, 0.400f, 0.361f, 0.4f, PB + " Titanium", metal: 1f),

        // Masonry, stone and the ground.
        ["Concrete"] = M(0.51f, 0.51f, 0.51f, 0.8f, PB + " Concrete (Lagarde 2011); cast, unpainted"),
        ["Brick"] = M(0.262f, 0.095f, 0.061f, 0.9f, PB + " Brick"),
        ["Marble"] = M(0.830f, 0.791f, 0.753f, 0.1f, PB + " Marble; polished floor"),
        ["Tile"] = M(0.745f, 0.745f, 0.723f, 0.1f, PB + " Porcelain; glazed"),
        ["Asphalt"] = M(0.08f, 0.08f, 0.08f, 0.9f,
            "LBNL Heat Island Group, cool pavements: solar reflectance 0.05 new, 0.10 to 0.18 aged; a street's mid-life"),
        ["Granite"] = E(0.30f, 0.29f, 0.28f, 0.6f, "a grey granite; granites run from near white to near black"),
        ["Sandstone"] = E(0.45f, 0.33f, 0.20f, 0.85f, "a buff sandstone"),
        ["Rock"] = E(0.25f, 0.24f, 0.22f, 0.85f, "weathered grey rock"),
        ["Sand"] = M(0.440f, 0.386f, 0.231f, 0.9f, PB + " Sand"),
        ["Gravel"] = E(0.30f, 0.29f, 0.27f, 0.95f, "grey crushed stone"),
        ["Dirt"] = E(0.21f, 0.16f, 0.11f, 0.95f, "dry brown soil"),
        ["Clay"] = E(0.35f, 0.20f, 0.12f, 0.9f, "a red-brown clay"),
        ["Snow"] = M(0.85f, 0.85f, 0.85f, 0.5f, PB + " Snow (Lagarde 2011)"),
        ["Ice"] = M(1f, 1f, 1f, 0.5f, PB + " Ice", through: 0.9f, ior: 1.31f),
        ["Water"] = M(1f, 1f, 1f, 0f, PB + " Water", through: 1f, ior: 1.33f),

        // Plants.
        ["Grass"] = E(0.08f, 0.15f, 0.04f, 0.9f, "green lawn; a leaf reflects little but green in the visible"),
        ["Foliage"] = E(0.05f, 0.11f, 0.03f, 0.8f, "a tree's crown, darker than a lawn for its shadowed depth"),

        // Wood.
        ["Wood"] = E(0.42f, 0.27f, 0.15f, 0.6f, "a mid-brown wood, finished"),
        ["Oak"] = E(0.40f, 0.26f, 0.14f, 0.6f, "oak, finished"),
        ["Pine"] = E(0.60f, 0.43f, 0.25f, 0.6f, "pine, finished"),
        ["Maple"] = E(0.65f, 0.50f, 0.33f, 0.5f, "maple, finished"),
        ["Plywood"] = E(0.55f, 0.40f, 0.25f, 0.8f, "plywood, bare"),
        ["MDF"] = E(0.45f, 0.33f, 0.22f, 0.8f, "bare MDF"),
        ["HollowDoor"] = E(0.45f, 0.30f, 0.17f, 0.5f, "a veneered hollow-core door"),
        ["TimberFloor"] = E(0.40f, 0.26f, 0.14f, 0.35f, "varnished boards"),
        ["Cardboard"] = E(0.46f, 0.30f, 0.15f, 0.9f, "unbleached kraft liner; USGS measured a brown box (splib, GDS371), not yet read"),

        // Walls and ceilings inside.
        ["Plaster"] = E(0.75f, 0.74f, 0.71f, 0.9f, "plaster painted in an off-white emulsion"),
        ["AcousticTile"] = E(0.82f, 0.82f, 0.80f, 0.95f, "mineral ceiling tile; makers' data sheets give light reflectance 0.8 to 0.9"),
        ["GlassWool"] = E(0.60f, 0.45f, 0.15f, 1f, "yellow insulation batts"),
        ["Foam"] = E(0.10f, 0.10f, 0.10f, 1f, "charcoal acoustic foam"),

        // Glass and clear plastics: transmission and index from PB, drawn as glass from stage 4.
        ["Glass"] = M(1f, 1f, 1f, 0f, PB + " Glass (soda-lime)", through: 1f, ior: 1.52f),
        ["LaminatedGlass"] = M(1f, 1f, 1f, 0f, PB + " Glass (soda-lime)", through: 1f, ior: 1.52f),
        ["Acrylic"] = M(1f, 1f, 1f, 0f, PB + " Plastic (Acrylic)", through: 1f, ior: 1.49f),
        ["Polycarbonate"] = M(1f, 1f, 1f, 0f, PB + " Plastic (PC)", through: 1f, ior: 1.58f),

        // Plastics and rubber. A plastic's colour is its dye's, so only the black of carbon-filled rubber is measured.
        ["Plastic"] = E(0.40f, 0.40f, 0.40f, 0.4f, "a grey moulded plastic"),
        ["PVC"] = E(0.80f, 0.80f, 0.78f, 0.4f, "white uPVC, as pipes and window frames are"),
        ["Nylon"] = E(0.70f, 0.69f, 0.65f, 0.5f, "natural nylon, off-white"),
        ["Rubber"] = M(0.023f, 0.023f, 0.023f, 0.7f, PB + " Tire"),
        ["BootRubber"] = M(0.023f, 0.023f, 0.023f, 0.7f, PB + " Tire"),

        // Cloth, leather and people.
        ["Carpet"] = E(0.20f, 0.18f, 0.16f, 1f, "a mid-grey commercial carpet"),
        ["Fabric"] = E(0.30f, 0.28f, 0.26f, 1f, "upholstery of no colour in particular"),
        // Garment cloths sound as Fabric (aliases in AcousticRegistry) and look as themselves. No open measurement of
        // cloth reflectance was found (physicallybased.info has none; USGS splib07 not read), so each is an estimate.
        // A garment's dye comes from the person's palette; these are the undyed or typical cloth.
        ["Cotton"] = E(0.55f, 0.53f, 0.50f, 1f, "undyed cotton, light cream; the dye comes from the palette"),
        ["Denim"] = E(0.06f, 0.10f, 0.20f, 1f, "indigo twill, worn mid-blue (sRGB about 70, 95, 130)"),
        ["Wool"] = E(0.40f, 0.37f, 0.32f, 1f, "undyed wool, oatmeal grey; the dye comes from the palette"),
        ["Canvas"] = E(0.55f, 0.50f, 0.40f, 1f, "undyed canvas"),
        ["Leather"] = E(0.20f, 0.10f, 0.05f, 0.5f, "brown leather"),
        ["Skin"] = M(0.623f, 0.433f, 0.343f, 0.5f, PB + " Skin III (Fitzpatrick type III, measured spectra)"),
        ["Audience"] = E(0.20f, 0.18f, 0.17f, 0.9f, "a crowd in clothes of every colour, seen together"),
    };

    /// <summary>The card of <paramref name="material"/> or its alias; an unknown name has Generic's, as it sounds.</summary>
    public static LightCard Of(string? material)
    {
        if (string.IsNullOrEmpty(material)) return Cards["Generic"];
        if (Cards.TryGetValue(material, out var card)) return card;
        return Cards.TryGetValue(AcousticRegistry.Canonical(material), out card) ? card : Cards["Generic"];
    }

    /// <summary>Whether <paramref name="material"/> has a card of its own, not Generic's by default.</summary>
    public static bool Has(string material) => Cards.ContainsKey(material);

    /// <summary>Every material with a card.</summary>
    public static IEnumerable<string> Names => Cards.Keys;
}
