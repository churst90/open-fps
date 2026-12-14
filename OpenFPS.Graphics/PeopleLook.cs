using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// What a person is drawn in (docs/GRAPHICS.md, stage 7, step 3): a skin colour on a continuous melanin axis and the
/// colours of their top and their bottoms (<see cref="Wardrobe"/>), each a pure function of the person's id, so every client draws the same
/// person and nothing is sent. Skin is drawn with Filament's subsurface model and clothes with its cloth model
/// (<see cref="Scene.Person"/>); shoes and eyes keep the flat card colours of their materials.
/// </summary>
public static class PeopleLook
{
    /// <summary>A person's skin: its albedo (linear), the colour of the light that has come through it, how thick it
    /// is to Filament's subsurface model (0 thin, 1 opaque), and its roughness.</summary>
    public readonly record struct Skin(Vector3 Albedo, Vector3 Subsurface, float Thickness, float Roughness);

    /// <summary>A garment's colour as the cloth model takes it: albedo (linear), roughness, the sheen's colour and the
    /// wrap of light round the terminator.</summary>
    public readonly record struct Cloth(Vector3 Albedo, float Roughness, Vector3 Sheen, float Wrap);

    /// <summary>Everything a person's skin and clothes are drawn from.</summary>
    public readonly record struct Dress(Skin Skin, Cloth Top, Cloth Bottoms);

    // physicallybased.info (CC0), "Skin I" to "Skin VI": the colour of skin by Fitzpatrick type (a scale of sun
    // sensitivity, not of anyone's origin), linear sRGB, roughness 0.5, from measured reflectance spectra
    // (Jacques 2013, Bashkatov et al. 2005; the melanin and blood model of Donner and Jensen 2006).
    internal static readonly Vector3[] Anchors =
    {
        new(0.847f, 0.638f, 0.552f),   // Skin I
        new(0.799f, 0.485f, 0.347f),   // Skin II
        new(0.623f, 0.433f, 0.343f),   // Skin III
        new(0.436f, 0.227f, 0.131f),   // Skin IV
        new(0.283f, 0.148f, 0.079f),   // Skin V
        new(0.090f, 0.050f, 0.020f),   // Skin VI
    };

    /// <summary>The roughness physicallybased.info gives every skin.</summary>
    public const float SkinRoughness = 0.5f;

    // How thick skin is to Filament's subsurface model, which adds the light that has come through (1 - thickness) of
    // the time: an ESTIMATE, set by eye so a face shows its warmth at the edge of a shadow and no more.
    private const float SkinThickness = 0.65f;

    // How far light travels in the flesh before it leaves again, mm: an ESTIMATE of the dermis' first couple of
    // millimetres, the depth the subsurface colour below is worked at.
    private const float SkinDepthMm = 2f;

    // Jensen, Marschner, Levoy and Hanrahan 2001 ("A practical model for subsurface light transport"), their skin 1:
    // the reduced scattering coefficient and the absorption of skin, per mm, at red, green and blue, measured on a
    // forearm. The light that comes back out has gone a depth of the diffusion's effective transport
    // sigma_tr = sqrt(3 sigma_a (sigma_a + sigma_s')), which takes blue far sooner than red.
    private static readonly Vector3 ReducedScattering = new(0.74f, 0.88f, 1.01f);
    private static readonly Vector3 Absorption = new(0.032f, 0.17f, 0.48f);

    /// <summary>
    /// A person's place on the melanin axis, 0 to 1: 0 is Skin I, 1 is Skin VI and the four between are evenly spaced.
    /// A plain draw over the axis from the id, until step 5 draws it from the population's tables; this is the one
    /// function that step replaces.
    /// </summary>
    public static float MelaninOf(int id) => Paints.Unit(Salted(id, 0x51A1));

    // The haemoglobin of the blood near the surface, -1 (little) to 1 (much), by the same id.
    private static float BloodOf(int id) => Paints.Unit(Salted(id, 0x7C3B)) * 2f - 1f;

    private static int Salted(int id, int salt) => unchecked(id * 0x2545F491 + salt);

    /// <summary>
    /// Skin at <paramref name="melanin"/> on the axis, 0 to 1: the six anchors joined as exponentials, since light
    /// is taken up by melanin as exp(-k * melanin) (Beer-Lambert), so a colour between two anchors is their
    /// geometric mean, not their average. <paramref name="blood"/>, -1 to 1, is the haemoglobin shift: blood takes
    /// green and then blue and leaves red, so more of it reddens by taking up to 5 percent of the green and 3 of the
    /// blue, scaled by the skin's own lightness since melanin hides it (an ESTIMATE, for the eye to judge). Anchors
    /// are reached exactly at <paramref name="blood"/> 0.
    /// </summary>
    public static Skin SkinAt(float melanin, float blood)
    {
        float at = Math.Clamp(melanin, 0f, 1f) * (Anchors.Length - 1);
        int lo = Math.Min((int)at, Anchors.Length - 2);
        float f = at - lo;
        Vector3 a = Anchors[lo], b = Anchors[lo + 1];
        var albedo = new Vector3(Geometric(a.X, b.X, f), Geometric(a.Y, b.Y, f), Geometric(a.Z, b.Z, f));
        float lightness = Math.Clamp(Luminance(albedo) / Luminance(Anchors[0]), 0f, 1f);
        float shift = Math.Clamp(blood, -1f, 1f) * lightness;
        albedo = new Vector3(albedo.X, albedo.Y * (1f - 0.05f * shift), albedo.Z * (1f - 0.03f * shift));
        return new Skin(albedo, Subsurface(albedo), SkinThickness, SkinRoughness);
    }

    /// <summary>
    /// The colour of the light that has come through skin of this albedo. Filament adds it to the diffuse light as it
    /// is, not multiplied by the albedo, so it must carry the albedo itself: melanin takes light in the epidermis
    /// before the flesh scatters it back, so skin with a tenth of Skin I's albedo sends a tenth of the scattered light.
    /// It is the albedo times a tint, the root of the share of each channel that survives <see cref="SkinDepthMm"/> of
    /// flesh by Jensen's figures (red far, blue hardly) scaled to its brightest: a slight reddening of the skin's own
    /// colour, never a colour of its own. The first version added Jensen's red-orange dimmed only by the root of the
    /// albedo, which lifted Skin VI by half again, as measured, and made it amber.
    /// </summary>
    internal static Vector3 Subsurface(Vector3 albedo)
    {
        Vector3 sigmaTr = Vector3.SquareRoot(3f * Absorption * (Absorption + ReducedScattering));
        Vector3 through = new(MathF.Exp(-sigmaTr.X * SkinDepthMm), MathF.Exp(-sigmaTr.Y * SkinDepthMm), MathF.Exp(-sigmaTr.Z * SkinDepthMm));
        through /= MathF.Max(through.X, MathF.Max(through.Y, through.Z));
        return albedo * Vector3.SquareRoot(through);
    }

    private static float Geometric(float a, float b, float f) => MathF.Exp(MathF.Log(a) * (1f - f) + MathF.Log(b) * f);
    private static float Luminance(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    /// <summary>The skin of the person with entity id <paramref name="id"/>.</summary>
    public static Skin SkinOf(int id) => SkinAt(MelaninOf(id), BloodOf(id));

    // Roughness, sheen strength and wrap by material (the table the doc below describes), looked up, not tested by name.
    private static readonly Dictionary<string, (float Roughness, float Sheen, float Wrap)> Weaves = new()
    {
        ["Cotton"] = (0.85f, 0.50f, 0.15f), ["Denim"] = (0.90f, 0.35f, 0.12f),
        ["Wool"] = (0.95f, 0.65f, 0.20f), ["Fabric"] = (0.55f, 0.50f, 0.05f),
    };

    /// <summary>
    /// A woven cloth of this colour as the cloth model draws it: roughness, a sheen and a wrap of light round the
    /// terminator, by the garment's material. ESTIMATES, set by eye in the stills, not measured: cotton is matte
    /// (0.85) with the sheen of Filament's own default at half strength and a wrap of 0.15; denim is a twill, rougher
    /// (0.90) and with less sheen; wool is fuzzy, roughest (0.95) with a stronger, softer sheen and more wrap; the
    /// nylon of a rain jacket ("Fabric") is smoother (0.55) with a sheen of its own and no wrap.
    /// </summary>
    public static Cloth ClothOf(Vector3 albedo, string material = "Cotton")
    {
        var (roughness, sheen, wrap) = Weaves.GetValueOrDefault(material, Weaves["Cotton"]);
        return new(albedo, roughness, Vector3.Max(Vector3.SquareRoot(albedo) * sheen, new Vector3(0.04f)), wrap);
    }

    /// <summary>What the person with entity id <paramref name="id"/> is drawn in on a dry mild day.</summary>
    public static Dress Of(int id) => Of(id, Wardrobe.Weather.Mild);

    /// <summary>What the person is drawn in in <paramref name="weather"/>.</summary>
    public static Dress Of(int id, Wardrobe.Weather weather) => Of(id, Wardrobe.Of(id, weather));

    /// <summary>What the person is drawn in when they wear <paramref name="outfit"/>.</summary>
    public static Dress Of(int id, Wardrobe.Outfit outfit)
        => new(SkinOf(id), ClothOf(outfit.TopColour, outfit.TopMaterial), ClothOf(outfit.BottomColour, outfit.BottomMaterial));
}
