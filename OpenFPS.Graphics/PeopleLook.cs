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
    // sensitivity, not of anyone's origin), linear sRGB, from measured reflectance spectra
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

    /// <summary>
    /// Filament's perceptual roughness for every skin, 0.63: alpha 0.40, the middle of the Torrance-Sparrow m of 0.3 to 0.5
    /// measured on faces (Weyrich et al. 2006). The head mesh has none of the pores and wrinkles those fits were made on,
    /// and a street lamp or headlamp is a point light here, so the earlier 0.5 (physicallybased.info's, alpha 0.25) drew
    /// small, white, mirror-like spots; at 0.63 the peak of the specular lobe is 2.6 times lower and the spot broader.
    /// </summary>
    public const float SkinRoughness = 0.63f;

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

    // Who the crowd is, for skin only. Census Bureau, "Annual Estimates of the Resident Population by Sex, Race, and
    // Hispanic Origin for the United States: April 1, 2020 to July 1, 2025" (NC-EST2025-SR11H, Vintage 2025), column
    // July 1, 2025, total 341,784,857. Groups are exclusive: Hispanic of any race 70,145,126; not Hispanic and one race
    // White 191,766,696, Black 41,905,537, Asian 22,716,301; the rest (not Hispanic and American Indian and Alaska
    // Native, Native Hawaiian and Other Pacific Islander or two or more races) is what is left, 15,251,197. Shares in
    // percent, in the order Hispanic, White, Black, Asian, other. The group is read once, here, to pick a type, and is
    // never stored, shown or used for anything else.
    private static readonly double[] GroupShare = { 20.52, 56.11, 12.26, 6.65, 4.46 };

    // Fitzpatrick type I to VI, percent, by group (He et al. 2014, J Am Acad Dermatol 71(4):731-737, Table II, n=3,379
    // in California; the type is a scale of sun sensitivity, not of anyone's origin). Rows follow GroupShare: Latino,
    // White, Black, Asian, and for the other group the share-weighted mix of those four (He et al. has no row for it:
    // an ESTIMATE).
    private static readonly double[][] TypeShare = BuildTypeShare();

    private static double[][] BuildTypeShare()
    {
        double[] latino = { 7.9, 10.8, 18.7, 27.8, 22.5, 11.7 };
        double[] white = { 9.5, 21.7, 29.5, 21.4, 12.3, 5.5 };
        double[] black = { 1.4, 3.0, 6.5, 11.5, 29.1, 48.4 };
        double[] asian = { 1.3, 5.9, 13.0, 26.2, 33.5, 19.9 };
        double[][] four = { latino, white, black, asian };
        var other = new double[6];
        double weight = 0;
        for (int g = 0; g < 4; g++)
        {
            weight += GroupShare[g];
            for (int t = 0; t < 6; t++) other[t] += GroupShare[g] * four[g][t];
        }
        for (int t = 0; t < 6; t++) other[t] /= weight;
        return new[] { latino, white, black, asian, other };
    }

    private static int Pick(double[] share, float u)
    {
        double at = u * share.Sum(), run = 0;
        for (int i = 0; i < share.Length - 1; i++)
        {
            run += share[i];
            if (at < run) return i;
        }
        return share.Length - 1;
    }

    /// <summary>The Fitzpatrick type, 0 (I) to 5 (VI), the id draws: a group from the Census shares, then a type from that group's row.</summary>
    internal static int TypeOf(int id) => Pick(TypeShare[GroupOf(id)], Paints.Unit(Salted(id, 0x2F6D)));

    /// <summary>The draw's group, 0 to 4 as <see cref="GroupShare"/> lists them. For the type draw and its test only.</summary>
    internal static int GroupOf(int id) => Pick(GroupShare, Paints.Unit(Salted(id, 0x51A1)));

    /// <summary>
    /// A person's place on the melanin axis, 0 to 1: 0 is Skin I, 1 is Skin VI and the four between are evenly spaced.
    /// The id draws a Fitzpatrick type (<see cref="TypeOf"/>), then a position evenly across that type's band of the
    /// axis, one anchor spacing wide (a fifth) and centred on its anchor, so people are not six fixed tints. Skin I
    /// and VI sit at the ends of the axis, so their bands are the half that lies on the axis.
    /// </summary>
    public static float MelaninOf(int id)
    {
        int type = TypeOf(id);
        float lo = Math.Max(type / 5f - 0.1f, 0f);
        float hi = Math.Min(type / 5f + 0.1f, 1f);
        return lo + (hi - lo) * Paints.Unit(Salted(id, 0x6B1D));
    }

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
