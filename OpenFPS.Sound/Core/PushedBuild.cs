namespace OpenFPS.Sound.Core;

/// <summary>One wheel of a pushed thing: where it stands, its wheel and tread, and how it hangs from the frame
/// (docs/CONTACT_IN_TIME.md section 12). Along is forward of the frame's middle, across to its left, metres.</summary>
public readonly record struct Caster(
    float Along, float Across, float DiameterMetres, float TreadWidthMetres, string Tread, string Hub,
    float WheelKg, float ForkKg, bool Swivels, float TrailMetres, float PlayMetres);

/// <summary>Where a loose panel touches what holds it (docs/CONTACT_IN_TIME.md section 13). The seat moves with the frame
/// at <paramref name="Along"/>, <paramref name="Across"/> and <paramref name="Height"/> above the castors' mounts, and,
/// when <paramref name="OnPanel"/> names another loose panel, with that panel's wire where it is touched there
/// (<paramref name="SeatU"/>, <paramref name="SeatV"/>, fractions of its sides). The panel is pressed onto the seat
/// along the seat's normal, which leans <paramref name="UpShare"/> of the way up (1 resting on top, 0 against an
/// upright), by <paramref name="Preload"/> of its weight, and moves off it as <paramref name="Moving"/> of its mass:
/// all of it hopping in its hinge loops, a third when it swings about its hinge and touches at its far edge. It
/// touches with its own wire at (<paramref name="TouchU"/>, <paramref name="TouchV"/>).</summary>
public readonly record struct LooseSeat(
    float Along, float Across, float Height, float UpShare, float Preload, float Moving,
    float TouchU, float TouchV, int OnPanel = -1, float SeatU = 0f, float SeatV = 0f);

/// <summary>A panel of wire that hangs on the frame with play and is not fixed to it: a gate, a child seat's flap, a
/// tray on brackets. Its wire is the basket's; its seats are where it knocks.</summary>
public readonly record struct LoosePanel(string Name, float MassKg, float LengthMetres, float WidthMetres, LooseSeat[] Seats);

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
    Caster[] Casters, LoosePanel[]? Loose = null)
{
    /// <summary>The panels that hang loose on it.</summary>
    public LoosePanel[] LoosePanels => Loose ?? Array.Empty<LoosePanel>();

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
    ///
    /// Three panels hang loose, as on every nesting cart (estimates, none published): the back gate, 520 by 400 mm and
    /// 2 kg, that swings in when carts nest, hangs from loops round the top rail with play and leans 5 degrees back onto
    /// its stops at the bottom; the child seat's flap, 400 by 220 mm and 0.8 kg, hanging in loops on the handle's rail
    /// above the gate and lying 10 degrees off it; and the tray under the basket, 700 by 420 mm and 1.5 kg, lying in
    /// brackets on the chassis. A panel leaning at an angle on a seat at its far edge is pressed there by half the sine
    /// of the angle of its weight and moves there as a third of its mass (a uniform panel about its hinge).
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
        },
        new[]
        {
            new LoosePanel("back gate", 2.0f, 0.52f, 0.40f, new[]
            {
                new LooseSeat(-0.43f, 0f, 0.85f, 1f, 1f, 1f, 0.5f, 0.06f),
                new LooseSeat(-0.43f, 0f, 0.45f, 0f, Leaning(5f), 1f / 3f, 0.5f, 0.94f),
            }),
            new LoosePanel("child seat flap", 0.8f, 0.40f, 0.22f, new[]
            {
                new LooseSeat(-0.43f, 0f, 0.88f, 1f, 1f, 1f, 0.5f, 0.06f),
                new LooseSeat(-0.42f, 0f, 0.62f, 0f, Leaning(10f), 1f / 3f, 0.5f, 0.9f, OnPanel: 0, SeatU: 0.5f, SeatV: 0.6f),
            }),
            new LoosePanel("bottom tray", 1.5f, 0.70f, 0.42f, new[]
            {
                new LooseSeat(0f, 0f, 0f, 1f, 1f, 1f, 0.06f, 0.08f),
            }),
        });

    /// <summary>What presses a panel hanging from its hinge onto a seat at its far edge, leaning
    /// <paramref name="degrees"/> off the upright: its weight's moment about the hinge, sin(angle) L / 2, over L.</summary>
    private static float Leaning(float degrees) => MathF.Sin(degrees * MathF.PI / 180f) / 2f;

    private static Caster Wheel(float along, float across)
        => new(along, across, 0.125f, 0.032f, "Rubber", "Plastic", 0.25f, 0.15f, Swivels: true,
               TrailMetres: 0.035f, PlayMetres: 0.0002f);
}
