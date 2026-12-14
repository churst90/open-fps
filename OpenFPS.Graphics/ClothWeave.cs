namespace OpenFPS.Graphics;

/// <summary>
/// The weave a garment is drawn with and how thick it is (docs/GRAPHICS.md, stage 7, step 3, step 2). The weaves are the
/// four layers of the cloth atlas the graphics library makes at start (native/weave.h): they are laid on the body's rest
/// pose at their real size, and the garment stands out from the skin by its thickness, so it reads as a layer over it.
/// Which weave a garment has follows from what it is; the wardrobe rule picks garments, this only follows them.
/// </summary>
public static class ClothWeave
{
    /// <summary>A weave of the atlas, by its layer.</summary>
    public enum Kind { Jersey = 0, Twill = 1, Plain = 2, Wool = 3 }

    /// <summary>A garment's weave and the thickness that lifts it off the skin, metres.</summary>
    public readonly record struct Cloth(Kind Weave, float ThicknessMetres);

    // Thicknesses are ESTIMATES from textile references (ISO 5084 measures them at 0.5 kPa): a single-jersey t-shirt
    // 0.5 to 0.8 mm, a 12 oz denim about 0.9 mm (jeans 0.8 to 1.2), a poplin shirt 0.2 to 0.3 mm, a knitted jumper 2
    // to 4 mm.
    private static readonly float[] ThicknessOf = { 0.0007f, 0.0009f, 0.00025f, 0.003f };

    /// <summary>The cloth of a surface of <see cref="Human.Surface"/>: a top is cotton jersey and bottoms are twill
    /// (denim, chinos), until the wardrobe gives garments a kind.</summary>
    public static Cloth Of(int surface)
    {
        var kind = surface == (int)Human.Surface.Top ? Kind.Jersey : Kind.Twill;
        return new Cloth(kind, ThicknessOf[(int)kind]);
    }
}
