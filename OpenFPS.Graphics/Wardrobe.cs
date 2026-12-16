using System.Numerics;
using OpenFPS.Geometry;
using OpenFPS.Materials;

namespace OpenFPS.Graphics;

/// <summary>
/// What a person wears (docs/GRAPHICS.md, stage 7, step 3, step 3): a pure function of the person's id, who they are
/// (<see cref="Population"/>) and the weather, so every client dresses the same person the same way and nothing is
/// sent. Players will be drawn by the same rule from their account's id until they choose a look (step 8).
///
/// <para>How much people wear follows the air temperature: Schiavon and Lee 2013 (Building and Environment 59, 250-260)
/// give median clothing insulation of 0.50 clo in summer and 0.66 clo in winter. The garments below carry insulation
/// values of the order ASHRAE 55 and ISO 9920 list (a T-shirt 0.08 clo, a long-sleeved shirt 0.25, a thick sweater
/// 0.36, trousers 0.24, shorts 0.08, a coat 0.60; recalled, not re-read from the standards), so an outfit's total can
/// be checked against Schiavon and Lee's medians. Everything else here is an ESTIMATE: the cut-off temperatures, the
/// spread of each person's own comfort, the colours and their shares. No open source gives a wardrobe or a clothing
/// colour distribution for US pedestrians (the plan's decision 3), so the values are set to be looked at, not taken as
/// measured.</para>
///
/// <para>Each person feels the air as warmer or colder than it is by a fixed amount drawn from the id (a spread of
/// about 3 degrees; older people feel colder), and chooses by that felt temperature. So as the weather sweeps one way a
/// person's outfit changes at fixed temperatures of their own, in one direction, and never flickers back: the rule has
/// no state, and a person changes only when the weather crosses their own cut-off.</para>
/// </summary>
public static class Wardrobe
{
    /// <summary>The air temperature in degrees Celsius and the rain, mm per hour of water falling (snow and hail by
    /// their water equivalent).</summary>
    public readonly record struct Weather(float TemperatureC, float RainMmPerHour)
    {
        /// <summary>A dry mild day, what a crowd wears before it is told the weather.</summary>
        public static readonly Weather Mild = new(20f, 0f);
    }

    /// <summary>The top: a T-shirt or a short-sleeved shirt in warm air, a long-sleeved shirt in cool air, a jumper, a
    /// coat, or a rain jacket. Only the sleeve and the colour and material can be drawn today (the shell is the
    /// body's own skin, step 6 fits a coat's hem, a hood and a collar).</summary>
    public enum TopKind { Tee, Shirt, Jumper, Jacket, Coat }

    /// <summary>The bottoms: shorts or a skirt (bare lower legs), trousers or jeans. Today a skirt is drawn as shorts.</summary>
    public enum BottomKind { Shorts, Skirt, Trousers, Jeans }

    /// <summary>What a person wears: the garments, their colours and materials, and the clothing insulation they add up
    /// to, clo.</summary>
    public readonly record struct Outfit(TopKind Top, bool LongSleeves, BottomKind Bottoms, Vector3 TopColour, string TopMaterial,
                                         Vector3 BottomColour, string BottomMaterial, bool RainLayer, float Clo)
    {
        /// <summary>Whether the lower legs are bare: shorts or a skirt.</summary>
        public bool BareLegs => Bottoms is BottomKind.Shorts or BottomKind.Skirt;

        /// <summary>What the shell can show: the length of the sleeve and of the legs. The outfits that differ only in
        /// colour share one.</summary>
        public Cut Cut => new(LongSleeves, BareLegs);

        /// <summary>Whether the outfit wants the fitted coat, skirt or hood (step 6).</summary>
        public bool WantsCoat => Top == TopKind.Coat;
        public bool WantsSkirt => Bottoms == BottomKind.Skirt;
        public bool WantsHood => RainLayer;

        /// <summary>The fitted garments the outfit asks for, as bits: coat 1, skirt 2, hood 4. A change in this, like a
        /// change of <see cref="Cut"/>, changes the body's meshes and makes it again.</summary>
        public byte GarmentSet => (byte)((WantsCoat ? 1 : 0) | (WantsSkirt ? 2 : 0) | (WantsHood ? 4 : 0));

        /// <summary>Whether the rule wanted a garment the shells cannot show (a coat's length, a skirt, a hood).</summary>
        public bool WantsStep6 => GarmentSet != 0;
    }

    /// <summary>How long the sleeves and legs are drawn: the one thing of an outfit that changes the body's meshes.</summary>
    public readonly record struct Cut(bool LongSleeves, bool BareLegs);

    // Insulation, clo (ASHRAE 55 / ISO 9920, of the order; see the summary). The base is underwear, socks and shoes.
    private const float Base = 0.10f;
    private const float TeeClo = 0.08f, ShortShirtClo = 0.19f, LongShirtClo = 0.25f, JumperClo = 0.36f, JacketClo = 0.20f, CoatClo = 0.60f;
    private const float ShortsClo = 0.08f, SkirtClo = 0.14f, TrousersClo = 0.24f, JeansClo = 0.28f;

    // The felt temperature below which each is worn, degrees Celsius: ESTIMATES, read against Schiavon and Lee's
    // 0.50 clo summer and 0.66 clo winter medians (an outfit under a coat adds up to about 0.6 clo).
    private const float ShortSleevesFrom = 19f, JumperBelow = 11f, CoatBelow = 4f;
    private const float ShortsFromMen = 26f, ShortsFromWomen = 24f;

    // Rain: the share who put a rain layer on, by the rain's rate. A person's own draw against it, so more rain only
    // ever puts more of them in one. Warm rain is not cold, so fewer dress for it.
    private const float RainFullAtMmPerHour = 2.5f, RainLayerShare = 0.7f, WarmRainLayerShare = 0.3f, WarmFrom = 24f;

    /// <summary>The wardrobe of the person with entity id <paramref name="id"/> in <paramref name="weather"/>.</summary>
    public static Outfit Of(int id, Weather weather) => Of(id, Population.Of(id), weather);

    /// <summary>The same, for a person already drawn from the population.</summary>
    public static Outfit Of(int id, Population.Person person, Weather weather)
    {
        float felt = weather.TemperatureC + Comfort(id, person);
        bool coat = felt < CoatBelow;
        bool jumper = !coat && felt < JumperBelow;
        bool longSleeves = felt < ShortSleevesFrom;
        bool bare = felt >= (person.Male ? ShortsFromMen : ShortsFromWomen) && !coat;

        // The rain layer: worn over what is on, except where a coat is already.
        float rain = Math.Clamp(weather.RainMmPerHour / RainFullAtMmPerHour, 0f, 1f);
        float share = rain * (felt >= WarmFrom ? WarmRainLayerShare : RainLayerShare);
        bool layer = !coat && D(id, 0x3B1D) < share;

        TopKind top = coat ? TopKind.Coat : layer ? TopKind.Jacket : jumper ? TopKind.Jumper
                    : longSleeves ? TopKind.Shirt : D(id, 0x1D9F) < 0.55f ? TopKind.Tee : TopKind.Shirt;
        bool sleeves = longSleeves || coat || jumper || layer;
        BottomKind bottoms = bare ? (!person.Male && D(id, 0x4A93) < 0.45f ? BottomKind.Skirt : BottomKind.Shorts)
                           : D(id, 0x5C71) < 0.40f ? BottomKind.Jeans : BottomKind.Trousers;

        var (topColour, topMaterial) = TopOf(id, top);
        var (bottomColour, bottomMaterial) = BottomsOf(id, bottoms, coat);

        // What it adds up to: the base, the top (a short-sleeved or tee under a jumper or coat is the long shirt), the
        // layer over it, and the bottoms.
        float clo = Base + bottoms switch { BottomKind.Shorts => ShortsClo, BottomKind.Skirt => SkirtClo, BottomKind.Jeans => JeansClo, _ => TrousersClo };
        clo += top switch
        {
            TopKind.Tee => TeeClo,
            TopKind.Shirt => sleeves ? LongShirtClo : ShortShirtClo,
            TopKind.Jumper => TeeClo + JumperClo,
            TopKind.Jacket => (sleeves && felt < ShortSleevesFrom ? LongShirtClo : TeeClo) + JacketClo,
            _ => LongShirtClo + CoatClo,
        };
        return new Outfit(top, sleeves, bottoms, topColour, topMaterial, bottomColour, bottomMaterial, layer, clo);
    }

    /// <summary>
    /// How much warmer or colder the person feels the air than it is, degrees: a fixed amount from the id (about 3
    /// degrees' spread, a sum of three draws) and 2 degrees colder from 65 years. An ESTIMATE of the spread of
    /// preference, since people dress by habit as much as by the day's temperature.
    /// </summary>
    internal static float Comfort(int id, Population.Person person)
    {
        float spread = (D(id, 0x2F4D) + D(id, 0x6B83) + D(id, 0x7E19) - 1.5f) * 6f;
        return spread - (person.Years >= 65f ? 2f : 0f);
    }

    private static float D(int id, int salt) => Paints.Unit(unchecked(id * 0x2545F491 + salt));

    // A garment colour and its share of the people who wear one: ESTIMATES, not data. Mostly neutrals and a handful of
    // colours, plain only: no logos, words, faces or prints. Linear reflectances, a cloth's being dull. An entry with a
    // null colour is the undyed cloth: its light card's own colour.
    private readonly record struct Shade(Vector3? Colour, float Share);

    private static Vector3 V(float r, float g, float b) => new(r, g, b);

    // The T-shirt and the shirt, summer and cool: black and grey and white take about half.
    private static readonly Shade[] Shirts =
    {
        new(V(0.025f, 0.025f, 0.027f), 0.16f),   // black
        new(V(0.20f, 0.20f, 0.20f), 0.14f),      // grey
        new(null, 0.12f),                        // undyed cotton, cream white
        new(V(0.012f, 0.020f, 0.060f), 0.10f),   // navy
        new(V(0.30f, 0.21f, 0.12f), 0.07f),      // tan
        new(V(0.040f, 0.080f, 0.180f), 0.08f),   // denim blue
        new(V(0.26f, 0.030f, 0.030f), 0.07f),    // red
        new(V(0.040f, 0.140f, 0.060f), 0.06f),   // green
        new(V(0.050f, 0.120f, 0.360f), 0.07f),   // blue
        new(V(0.45f, 0.32f, 0.040f), 0.04f),     // yellow
        new(V(0.12f, 0.060f, 0.030f), 0.05f),    // brown
    };

    // The jumper: wool, darker and quieter.
    private static readonly Shade[] Jumpers =
    {
        new(V(0.20f, 0.20f, 0.20f), 0.20f),      // grey
        new(V(0.012f, 0.020f, 0.060f), 0.18f),   // navy
        new(V(0.025f, 0.025f, 0.027f), 0.15f),   // black
        new(null, 0.10f),                        // undyed wool, oatmeal
        new(V(0.12f, 0.020f, 0.035f), 0.08f),    // burgundy
        new(V(0.030f, 0.090f, 0.050f), 0.08f),   // bottle green
        new(V(0.12f, 0.060f, 0.030f), 0.08f),    // brown
        new(V(0.050f, 0.090f, 0.200f), 0.08f),   // blue
        new(V(0.26f, 0.030f, 0.030f), 0.05f),    // red
    };

    // The coat: dark neutrals.
    private static readonly Shade[] Coats =
    {
        new(V(0.025f, 0.025f, 0.027f), 0.34f),   // black
        new(V(0.07f, 0.07f, 0.07f), 0.18f),      // charcoal
        new(V(0.012f, 0.020f, 0.060f), 0.16f),   // navy
        new(V(0.30f, 0.20f, 0.10f), 0.10f),      // camel
        new(V(0.06f, 0.07f, 0.030f), 0.08f),     // olive
        new(V(0.20f, 0.20f, 0.20f), 0.08f),      // grey
        new(V(0.12f, 0.020f, 0.035f), 0.06f),    // burgundy
    };

    // The rain jacket: nylon in the colours rain gear is made in, a few of them bright.
    private static readonly Shade[] Jackets =
    {
        new(V(0.025f, 0.025f, 0.027f), 0.22f),   // black
        new(V(0.012f, 0.020f, 0.060f), 0.20f),   // navy
        new(V(0.20f, 0.20f, 0.20f), 0.14f),      // grey
        new(V(0.45f, 0.32f, 0.040f), 0.12f),     // yellow
        new(V(0.26f, 0.030f, 0.030f), 0.10f),    // red
        new(V(0.040f, 0.140f, 0.060f), 0.10f),   // green
        new(V(0.050f, 0.120f, 0.360f), 0.12f),   // blue
    };

    // Trousers and shorts in cotton: khaki and black and grey.
    private static readonly Shade[] Trousers =
    {
        new(V(0.025f, 0.025f, 0.027f), 0.28f),   // black
        new(V(0.30f, 0.21f, 0.12f), 0.22f),      // khaki
        new(V(0.12f, 0.12f, 0.12f), 0.16f),      // grey
        new(V(0.012f, 0.020f, 0.060f), 0.14f),   // navy
        new(V(0.12f, 0.060f, 0.030f), 0.08f),    // brown
        new(V(0.07f, 0.09f, 0.035f), 0.07f),     // olive
        new(null, 0.05f),                        // undyed cotton
    };

    // Jeans: blue denim or black denim. The blue is the denim light card's own colour.
    private const float BlackDenimShare = 0.20f;
    private static readonly Vector3 BlackDenim = V(0.030f, 0.030f, 0.033f);

    // Denim shorts, of the shorts worn in the heat.
    private const float DenimShortsShare = 0.25f;

    private static Vector3 Card(string material) => LightCards.Of(material).Color;

    private static Vector3 Pick(Shade[] table, float unit, string cloth)
    {
        float at = unit * table.Sum(s => s.Share);
        foreach (var s in table)
        {
            if (at < s.Share) return s.Colour ?? Card(cloth);
            at -= s.Share;
        }
        return table[^1].Colour ?? Card(cloth);
    }

    private static (Vector3 Colour, string Material) TopOf(int id, TopKind kind)
    {
        float u = D(id, 0x1B77);
        return kind switch
        {
            TopKind.Jumper => (Pick(Jumpers, u, "Wool"), "Wool"),
            TopKind.Coat => (Pick(Coats, u, "Wool"), "Wool"),
            TopKind.Jacket => (Pick(Jackets, u, "Fabric"), "Fabric"),
            _ => (Pick(Shirts, u, "Cotton"), "Cotton"),
        };
    }

    private static (Vector3 Colour, string Material) BottomsOf(int id, BottomKind kind, bool coat)
    {
        float u = D(id, 0x6E27);
        switch (kind)
        {
            case BottomKind.Jeans:
                return (D(id, 0x2A5B) < BlackDenimShare ? BlackDenim : Card("Denim"), "Denim");
            case BottomKind.Shorts when D(id, 0x2A5B) < DenimShortsShare:
                return (Card("Denim"), "Denim");
            default:
                // A coat is worn with wool trousers by some, the same colours.
                return (Pick(Trousers, u, "Cotton"), coat && D(id, 0x77A1) < 0.35f ? "Wool" : "Cotton");
        }
    }

    // The sleeves and the legs, drawn by which triangles of the skin are cloth. Bone names are those of the baked
    // skeleton; a hand is never cloth, and the sleeve ends at the wrist where the hand's bones begin.
    private static readonly Lazy<(bool[] Forearm, bool[] Shank)> Bones = new(() =>
    {
        var forearm = new bool[Human.BoneCount];
        var shank = new bool[Human.BoneCount];
        for (int b = 0; b < forearm.Length; b++)
        {
            string name = Human.BoneName(b);
            forearm[b] = name is "lowerarm_l" or "lowerarm_r";
            shank[b] = name is "calf_l" or "calf_r";
        }
        return (forearm, shank);
    });

    /// <summary>
    /// <paramref name="shape"/> cut for <paramref name="cut"/>: with long sleeves the skin triangles that ride the
    /// forearms are the top, and with bare legs the bottoms that ride the shins are skin. A triangle goes by the mean
    /// weight its corners give those bones (a half or a little under). The shape's geometry is the one given; only
    /// its surface slots change (a copy), so the mesh builders are not touched. The cut the shell already has, short
    /// sleeves and long legs, returns the shape itself.
    /// </summary>
    public static MeshAsset Recut(MeshAsset shape, int[] boneIndices, float[] boneWeights, Cut cut)
    {
        if (!cut.LongSleeves && !cut.BareLegs) return shape;
        var (forearm, shank) = Bones.Value;
        var surfaces = (byte[])shape.TriangleSurface.Clone();
        var indices = shape.Indices;
        // How much of the vertex rides the set's bones, 0 to 1. The surface borders were cut as lines at the elbow and
        // the waist, where two bones weigh the same: a vertex on that line rides either, so a triangle is judged by the
        // weight its corners give the set (the mean), never by each corner's top bone, which left a ring of skin there.
        float Rides(int vertex, bool[] set)
        {
            float sum = 0f;
            for (int k = 0; k < 4; k++)
                if (set[boneIndices[vertex * 4 + k]]) sum += boneWeights[vertex * 4 + k];
            return sum;
        }
        // A little under a half, so a triangle of three vertices on the cut line (each exactly half) goes with the cloth.
        const float Most = 0.45f;
        bool changed = false;
        for (int t = 0; t < surfaces.Length; t++)
        {
            int a = indices[t * 3], b = indices[t * 3 + 1], c = indices[t * 3 + 2];
            if (cut.LongSleeves && surfaces[t] == (byte)Human.Surface.Skin)
            {
                if ((Rides(a, forearm) + Rides(b, forearm) + Rides(c, forearm)) / 3f >= Most) { surfaces[t] = (byte)Human.Surface.Top; changed = true; }
            }
            else if (cut.BareLegs && surfaces[t] == (byte)Human.Surface.Bottoms)
            {
                if ((Rides(a, shank) + Rides(b, shank) + Rides(c, shank)) / 3f >= Most) { surfaces[t] = (byte)Human.Surface.Skin; changed = true; }
            }
        }
        return changed ? new MeshAsset(shape.Vertices, indices, surfaces, shape.Closed, shape.Convex) : shape;
    }
}
