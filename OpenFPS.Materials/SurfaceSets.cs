namespace OpenFPS.Materials;

/// <summary>
/// A scanned texture set a material is drawn with (docs/GRAPHICS.md section 5). The set gives the pattern and the
/// light card the level: the colour map is scaled so its mean is the card's albedo, the roughness map so its mean is
/// the card's roughness. Several materials may share a set, each at its own card.
/// </summary>
/// <param name="Id">"polyhaven/name" or "ambientcg/Name", the set's name where it was published.</param>
/// <param name="SizeMetres">The width of ground the set covers, so it is drawn at the real scale whatever it is on.</param>
/// <param name="SizeDeclared">The publisher gives the size; false for a set made by program, whose size is judged.</param>
/// <param name="Note">Why this set, and how an undeclared size was judged.</param>
public readonly record struct SurfaceSet(string Id, float SizeMetres, bool SizeDeclared, string Note)
{
    /// <summary>Who published it.</summary>
    public string Publisher => Id.StartsWith("polyhaven/", StringComparison.Ordinal) ? "Poly Haven" : "ambientCG";

    /// <summary>The name the publisher gives it.</summary>
    public string Name => Id[(Id.IndexOf('/') + 1)..];
}

/// <summary>
/// Which texture set each material is drawn with, or why it has none. Chosen 2026-12-08 from Poly Haven and ambientCG,
/// both public domain (CC0). Each set's pattern has to say what the card says about how the stuff was made: cast
/// concrete has no formwork lines, a lamp column is not corrugated. Among those, the set whose mean colour needs the
/// most even scaling to reach the card was taken, so the scaling stretches no channel's noise. A test keeps every
/// card with a set or a reason.
/// </summary>
public static class SurfaceSets
{
    /// <summary>The licence every set here is under.</summary>
    public const string Licence = "CC0 1.0";

    private static SurfaceSet P(string name, float metres, string note) => new("polyhaven/" + name, metres, true, note);
    private static SurfaceSet A(string name, float metres, string note) => new("ambientcg/" + name, metres, true, note);
    private static SurfaceSet AJudged(string name, float metres, string note) => new("ambientcg/" + name, metres, false, note);

    private static readonly SurfaceSet Iron = AJudged("Metal041A", 1.0f, "clean iron, an even mill finish; its faint mottle read as centimetres across");
    private static readonly SurfaceSet Brushed = AJudged("Metal009", 0.5f, "brushed sheet; the brush lines read as fractions of a millimetre apart");
    private static readonly SurfaceSet Veneer = P("oak_veneer_05", 1.0f, "finished oak veneer: grain and no board seams, so it claims no board width");
    private static readonly SurfaceSet MouldedPlastic = AJudged("Plastic010", 1.0f, "moulded plastic, nearly plain; its faint variation read as centimetres across");
    private static readonly SurfaceSet Tyre = A("Rubber004", 0.75f, "plain black rubber");

    private static readonly Dictionary<string, SurfaceSet> Sets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Generic"] = MouldedPlastic,
        ["Metal"] = Iron,
        ["SheetMetal"] = Iron,
        ["CastIron"] = Iron,
        ["Fence"] = AJudged("Metal038", 0.4f, "galvanised steel's zinc spangle; about forty spangles across, and hot-dip spangles run from a few millimetres to 2 cm"),
        ["Aluminium"] = Brushed,
        ["StainlessSteel"] = Brushed,
        ["Copper"] = Iron,
        ["Brass"] = Iron,
        ["Bronze"] = Iron,
        ["Lead"] = Iron,
        ["Titanium"] = Iron,
        ["Concrete"] = P("concrete_floor_worn_001", 3.0f, "plain cast concrete, no formwork lines: it is pavement and kerb as often as wall"),
        ["Brick"] = P("red_brick", 1.4f, "red brick in stretcher bond, the nearest hue to the card's"),
        ["Marble"] = AJudged("Marble012", 1.5f, "polished white marble with grey veins; veins read as a slab's width apart"),
        ["Tile"] = A("Tiles107", 1.0f, "white glazed wall and floor tiles"),
        ["Asphalt"] = P("asphalt_02", 3.0f, "road asphalt with its cracks, neutral grey like the card"),
        ["Granite"] = P("granite_tile", 2.3f, "grey granite slabs, as granite is laid in a street"),
        ["Sandstone"] = P("sandstone_blocks_08", 3.0f, "buff sandstone blocks, as sandstone is built"),
        ["Rock"] = P("rock_boulder_dry", 1.8f, "a weathered rock face"),
        ["Sand"] = P("sand_03", 2.0f, "dry sand"),
        ["Gravel"] = P("gravel_floor_02", 2.0f, "grey crushed stone"),
        ["Dirt"] = P("dry_mud_field_001", 3.0f, "dry bare soil, no litter on it: the ground under the whole city"),
        ["Clay"] = P("clay_floor_001", 2.0f, "bare red-brown clay"),
        ["Snow"] = P("snow_02", 2.0f, "settled snow"),
        ["Grass"] = A("Grass001", 1.4f, "a mown lawn, the nearest hue to the card's"),
        ["Wood"] = Veneer,
        ["Oak"] = Veneer,
        ["Pine"] = P("hinoki_planks", 1.89f, "finished softwood boards; hinoki is a cypress, the nearest kin to pine on either site"),
        ["Maple"] = P("oak_veneer_02", 1.0f, "a pale, even veneer standing in for maple's fine grain"),
        ["Plywood"] = P("plywood", 0.5f, "a plywood face veneer"),
        ["HollowDoor"] = Veneer,
        ["TimberFloor"] = P("wood_floor", 1.7f, "finished floorboards"),
        ["Plaster"] = P("painted_plaster_wall", 2.0f, "a painted plaster wall"),
        ["AcousticTile"] = A("OfficeCeiling001", 3.85f, "mineral ceiling tiles in their grid, 600 mm a tile"),
        ["Foam"] = AJudged("AcousticFoam001", 0.5f, "wedge acoustic foam; a panel is commonly half a metre"),
        ["Plastic"] = MouldedPlastic,
        ["PVC"] = MouldedPlastic,
        ["Nylon"] = MouldedPlastic,
        ["Rubber"] = Tyre,
        ["BootRubber"] = Tyre,
        ["Carpet"] = A("Carpet016", 1.7f, "a cut-pile carpet, the plainest scanned"),
        ["Fabric"] = P("poly_wool_herringbone", 0.27f, "a woven upholstery cloth, neutral like the card"),
        ["Canvas"] = A("Fabric061", 0.4f, "a plain weave"),
        ["Leather"] = A("Leather030", 0.45f, "brown grained leather, no seams"),
    };

    private static readonly Dictionary<string, string> Without = new(StringComparer.OrdinalIgnoreCase)
    {
        ["None"] = "never drawn",
        ["Glass"] = "clear: drawn as its own kind, by refraction and reflection",
        ["LaminatedGlass"] = "clear: drawn as its own kind, by refraction and reflection",
        ["Acrylic"] = "clear: drawn as its own kind, by refraction and reflection",
        ["Polycarbonate"] = "clear: drawn as its own kind, by refraction and reflection",
        ["Water"] = "drawn as its own kind, with ripples",
        ["Ice"] = "drawn with water, as its own clear kind",
        ["Foliage"] = "a tree's crown is leaves in depth, not a surface; it waits for trees",
        ["Skin"] = "waits for people (stage 7)",
        ["Audience"] = "waits for people (stage 7)",
        ["MDF"] = "no pattern to see: its fibres are under a millimetre and pressed even, so its card is its look",
        ["GlassWool"] = "lies inside walls and roofs, never a face in the open",
        ["Cardboard"] = "no scanned set (ambientCG's are procedural); a box's plain liner has no pattern, so its card is its look",
    };

    /// <summary>The set <paramref name="material"/> (or the material it is another name for) is drawn with, or false
    /// if it has none.</summary>
    public static bool TryGet(string material, out SurfaceSet set)
        => Sets.TryGetValue(material, out set) || Sets.TryGetValue(AcousticRegistry.Canonical(material), out set);

    /// <summary>Why <paramref name="material"/> has no set, or null if it has one.</summary>
    public static string? WhyNone(string material) => Without.TryGetValue(material, out var why) ? why : null;

    /// <summary>Every material with a set.</summary>
    public static IEnumerable<string> Names => Sets.Keys;

    /// <summary>Every set, once each.</summary>
    public static IEnumerable<SurfaceSet> Distinct => Sets.Values.Distinct();
}
