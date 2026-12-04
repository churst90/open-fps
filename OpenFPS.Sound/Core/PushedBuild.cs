namespace OpenFPS.Sound.Core;

/// <summary>One wheel of a pushed thing: where it stands, its wheel and tread, and how it hangs from the frame
/// (docs/CONTACT_IN_TIME.md section 12). Along is forward of the frame's middle, across to its left, metres.</summary>
public readonly record struct Caster(
    float Along, float Across, float DiameterMetres, float TreadWidthMetres, string Tread, string Hub,
    float WheelKg, float ForkKg, bool Swivels, float TrailMetres, float PlayMetres);

/// <summary>
/// A thing a person pushes, as a parts list (docs/CONTACT_IN_TIME.md section 11, step 1): the maker's mass and size,
/// the chassis tube that carries it, the wire basket on the chassis, and its wheels. Materials are names in the
/// registry. Every figure is the maker's where one is published; the rest are marked estimates where they are set.
/// </summary>
public sealed record PushedBuild(
    string Name, float MassKg, float LengthMetres, float WidthMetres, float HeightMetres,
    string Frame, float ChassisLengthMetres, float ChassisDiameterMetres, float ChassisWallMetres,
    float BasketLengthMetres, float BasketWidthMetres, float BasketVolumeLitres,
    float WireDiameterMetres, float WirePitchMetres,
    Caster[] Casters)
{
    /// <summary>The basket's floor as a wire grid, kg: the wires both ways at the pitch, of the frame's density.</summary>
    public float BasketFloorKg(float densityKgM3)
    {
        float wire = MathF.PI * WireDiameterMetres * WireDiameterMetres / 4f;
        float metres = BasketLengthMetres * BasketWidthMetres * 2f / MathF.Max(1e-3f, WirePitchMetres);
        return wire * metres * densityKgM3;
    }

    /// <summary>The whole basket's wire, floor, sides and ends, kg, its depth from the maker's volume.</summary>
    public float BasketKg(float densityKgM3)
    {
        float depth = BasketVolumeLitres * 1e-3f / MathF.Max(1e-3f, BasketLengthMetres * BasketWidthMetres);
        float area = BasketLengthMetres * BasketWidthMetres + 2f * depth * (BasketLengthMetres + BasketWidthMetres);
        return BasketFloorKg(densityKgM3) * area / MathF.Max(1e-3f, BasketLengthMetres * BasketWidthMetres);
    }

    /// <summary>
    /// Wanzl's ELT7/130 (brochure 1193, "ELT series"): 984 x 592 x 1,095 mm, 131 litres, 21.0 kg, four swivel castors
    /// of 125 mm, Wanzl's own castor a plastic wheel with a rubber tread on ball bearings; the chassis a flat oval pipe,
    /// the basket narrow-meshed steel wire. Tente's 125 mm castor (2875 series, RS listing) has a 32 mm tread and stands
    /// 153 mm high. Estimates, none published: the basket's 4 mm wire at a 25 mm pitch (its 1.25 m2 of mesh then weighs
    /// 9.7 kg, under half the cart), the chassis tube 30 mm across with a 1.5 mm wall, the wheel's 0.25 kg and the
    /// fork's 0.15, the trail 35 mm and the swivel's play 0.2 mm, and where the castors stand: the front pair close for
    /// nesting, the back pair wider, each in from the ends.
    /// </summary>
    public static PushedBuild ShoppingCart => new(
        "shopping cart (Wanzl ELT7/130)", 21.0f, 0.984f, 0.592f, 1.095f,
        "Metal", 0.86f, 0.030f, 0.0015f,
        0.86f, 0.52f, 131f,
        0.004f, 0.025f,
        new[]
        {
            Wheel(0.36f, 0.17f), Wheel(0.36f, -0.17f),
            Wheel(-0.34f, 0.23f), Wheel(-0.34f, -0.23f),
        });

    private static Caster Wheel(float along, float across)
        => new(along, across, 0.125f, 0.032f, "Rubber", "Plastic", 0.25f, 0.15f, Swivels: true,
               TrailMetres: 0.035f, PlayMetres: 0.0002f);
}
