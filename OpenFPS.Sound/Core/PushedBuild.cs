using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Physics;

namespace OpenFPS.Sound.Core;

/// <summary>One wheel of a pushed thing: where it stands, its wheel and tread and the tread's rolling figure
/// (<see cref="CastorTread"/>), and how it hangs from the frame (docs/CONTACT_IN_TIME.md section 12). Along is
/// forward of the frame's middle, across to its left, metres.</summary>
public readonly record struct Caster(
    float Along, float Across, float DiameterMetres, float TreadWidthMetres, string Tread, float Rolling, string Hub,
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

/// <summary>A plate or shell fixed to the frame, of its own material: a trolley's deck, a hand truck's nose plate, a
/// bin's walls. It is centred at <paramref name="Along"/> and <paramref name="Across"/>, its shape's first side lying
/// along the frame and its second across. The frame shakes it from where it is fixed; a deck is what things put on
/// the thing lie on, and they touch it too.</summary>
public readonly record struct BodyPanel(string Name, string Material, float MassKg, ItemShape Shape, float Along, float Across,
                                        bool Deck = false);

/// <summary>A panel of wire that hangs on the frame with play and is not fixed to it: a gate, a child seat's flap, a
/// tray on brackets. Its wire is the basket's; its seats are where it knocks.</summary>
public readonly record struct LoosePanel(string Name, float MassKg, float LengthMetres, float WidthMetres, LooseSeat[] Seats);

/// <summary>
/// A thing a person pushes, as a parts list (docs/CONTACT_IN_TIME.md section 11, step 1): the maker's mass and size,
/// the chassis tube that carries it, the wire basket on the chassis, the plates and shells fixed to it, and its wheels.
/// A thing with no chassis tube or no basket gives them zero size. Its length and width are as it is pushed: a thing
/// tipped back onto its wheels gives them as it stands tipped, along its frame's middle, which is where its weight
/// is. Materials are names in the registry. Every figure is the maker's where one is published; the rest are marked
/// estimates where they are set.
/// </summary>
public sealed record PushedBuild(
    string Name, float MassKg, float LengthMetres, float WidthMetres, float HeightMetres,
    string Frame, float ChassisLengthMetres, float ChassisDiameterMetres, float ChassisWallMetres,
    float BasketLengthMetres, float BasketWidthMetres, float BasketVolumeLitres,
    float WireDiameterMetres, float WirePitchMetres,
    Caster[] Casters, LoosePanel[]? Loose = null, float? TwistingTube = null, BodyPanel[]? Panels = null,
    float? HandleAlong = null)
{
    /// <summary>The panels that hang loose on it.</summary>
    public LoosePanel[] LoosePanels => Loose ?? Array.Empty<LoosePanel>();

    /// <summary>The plates and shells fixed to it.</summary>
    public BodyPanel[] FixedPanels => Panels ?? Array.Empty<BodyPanel>();

    /// <summary>Where the hand holds it, metres along: its back end unless it says.</summary>
    public float Handle => HandleAlong ?? -LengthMetres / 2f;

    /// <summary>The thing as the physics holds it: its box, its wheels and its handle (docs/CONTACT_IN_TIME.md section
    /// 15). The frame is what it is made of.</summary>
    public PushedFrame Body => new(Name, MassKg, LengthMetres, WidthMetres, HeightMetres,
        Casters.Select(c => new PushedWheel(c.Along, c.Across, c.DiameterMetres / 2f, c.Swivels, c.Swivels ? c.TrailMetres : 0f, c.Tread, c.Rolling)).ToArray(),
        Handle, Frame);

    /// <summary>Whether it has a wire basket.</summary>
    public bool HasBasket => BasketLengthMetres > 0f && BasketWidthMetres > 0f && WireDiameterMetres > 0f;

    /// <summary>How much of the chassis tube twists about its own length when the frame is twisted, metres: a closed
    /// chassis all of it, both rails and a tube across each end; one open at an end only the tube across the other.</summary>
    public float TwistingTubeMetres => TwistingTube ?? 2f * (ChassisLengthMetres + Casters.Max(c => MathF.Abs(c.Across)) * 2f);

    /// <summary>The basket's floor as a wire grid, kg: the wires both ways at the pitch, of the frame's density.</summary>
    public float BasketFloorKg(float densityKgM3)
    {
        if (!HasBasket) return 0f;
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
    /// the basket narrow-meshed steel wire. A nesting cart's chassis is open behind, its rails joined only across the
    /// front, so the next cart's nose slides in between them: twisting it twists only that front tube. Tente's 125 mm castor (2875 series, RS listing) has a 32 mm tread and stands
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
        },
        TwistingTube: 0.34f);

    /// <summary>
    /// A two-wheeled steel hand truck, tipped back 45 degrees onto its wheels (estimates of a common one, none from a
    /// maker's sheet): 1.2 m tall, 13 kg, a 25 mm tube with a 1.5 mm wall, a 350 by 200 mm nose plate of 5 mm steel,
    /// and two 250 mm wheels of solid rubber on plastic hubs, 60 mm wide, on a fixed axle 400 mm apart. Tipped, it is
    /// 850 mm long and as high; its weight is at its tube's middle, 400 mm behind the axle, and the hand at the top
    /// holds up what the axle does not.
    /// </summary>
    public static PushedBuild HandTruck => new(
        "hand truck", 13.0f, 0.85f, 0.45f, 0.85f,
        "Metal", 1.2f, 0.025f, 0.0015f,
        0f, 0f, 0f, 0f, 0f,
        new[] { Fixed(0.40f, 0.20f, 0.25f, 0.06f, 1.2f), Fixed(0.40f, -0.20f, 0.25f, 0.06f, 1.2f) },
        Panels: new[] { new BodyPanel("nose plate", "Metal", 2.75f, Plate(0.20f, 0.35f, 0.005f), 0.50f, 0f, Deck: true) },
        HandleAlong: -0.45f);

    /// <summary>
    /// A 240 litre wheelie bin to EN 840-1 (estimates of a common one: 1,070 by 580 by 740 mm, 12.5 kg, its walls 3.5
    /// mm of high-density polyethylene), tipped back 40 degrees onto two 200 mm wheels of rubber on plastic hubs, 50 mm
    /// wide, on a steel axle 480 mm apart. Tipped it is a metre long; there is no frame but the shell, which is its
    /// walls, floor and lid, so nothing twists and the walls take the wheels' knocks at their edges. The lid lies shut.
    /// </summary>
    public static PushedBuild WheelieBin => new(
        "wheelie bin (240 l)", 12.5f, 1.0f, 0.58f, 0.75f,
        "Plastic", 0f, 0f, 0f,
        0f, 0f, 0f, 0f, 0f,
        new[] { Fixed(0.45f, 0.24f, 0.20f, 0.05f, 0.6f), Fixed(0.45f, -0.24f, 0.20f, 0.05f, 0.6f) },
        Panels: new[]
        {
            new BodyPanel("back wall", "Plastic", 1.93f, Plate(1.0f, 0.58f, 0.0035f), 0.05f, 0f),
            new BodyPanel("front wall", "Plastic", 1.93f, Plate(1.0f, 0.58f, 0.0035f), -0.05f, 0f),
            new BodyPanel("left side", "Plastic", 2.46f, Plate(1.0f, 0.74f, 0.0035f), 0f, 0.29f),
            new BodyPanel("right side", "Plastic", 2.46f, Plate(1.0f, 0.74f, 0.0035f), 0f, -0.29f),
            new BodyPanel("floor", "Plastic", 1.43f, Plate(0.74f, 0.58f, 0.0035f), 0.40f, 0f, Deck: true),
            new BodyPanel("lid", "Plastic", 1.7f, Plate(0.76f, 0.60f, 0.004f), -0.45f, 0f),
        },
        HandleAlong: -0.50f);

    /// <summary>
    /// A flat-bed trolley (estimates of a common platform truck: 900 by 600 mm, 20 kg, a 2.5 mm steel deck on a frame
    /// of 25 mm tube, the push handle at the back), on four 125 mm castors of rubber on plastic: the pair at the handle
    /// swivelling, the pair at the front fixed.
    /// </summary>
    public static PushedBuild FlatBedTrolley => new(
        "flat-bed trolley", 20.0f, 0.9f, 0.6f, 0.95f,
        "Metal", 0.9f, 0.025f, 0.0015f,
        0f, 0f, 0f, 0f, 0f,
        new[]
        {
            Fixed(0.35f, 0.24f, 0.125f, 0.032f, 0.25f), Fixed(0.35f, -0.24f, 0.125f, 0.032f, 0.25f),
            Wheel(-0.35f, 0.24f), Wheel(-0.35f, -0.24f),
        },
        Panels: new[] { new BodyPanel("deck", "Metal", 10.6f, Plate(0.9f, 0.6f, 0.0025f), 0f, 0f, Deck: true) });

    /// <summary>
    /// A pram (estimates of a common one: 850 by 580 mm, 11 kg, a frame of 22 mm aluminium tube with a 1.2 mm wall,
    /// the seat and basket of cloth), on two fixed 280 mm back wheels of rubber on plastic, 45 mm wide, and two 180 mm
    /// front castors that swivel with a 40 mm trail.
    /// </summary>
    public static PushedBuild Pram => new(
        "pram", 11.0f, 0.85f, 0.58f, 1.05f,
        "Aluminum", 0.85f, 0.022f, 0.0012f,
        0f, 0f, 0f, 0f, 0f,
        new[]
        {
            new Caster(0.33f, 0.20f, 0.18f, 0.035f, "Rubber", CastorTread.SoftRubber, "Plastic", 0.2f, 0.1f, Swivels: true, TrailMetres: 0.04f, PlayMetres: 0.0002f),
            new Caster(0.33f, -0.20f, 0.18f, 0.035f, "Rubber", CastorTread.SoftRubber, "Plastic", 0.2f, 0.1f, Swivels: true, TrailMetres: 0.04f, PlayMetres: 0.0002f),
            Fixed(-0.30f, 0.27f, 0.28f, 0.045f, 0.45f), Fixed(-0.30f, -0.27f, 0.28f, 0.045f, 0.45f),
        });

    /// <summary>
    /// An airport luggage trolley (estimates of a common one: 1,000 by 600 mm, 25 kg, a frame of 30 mm steel tube, a
    /// 700 by 550 mm deck of 2 mm steel low over the floor), on two fixed 250 mm back wheels of rubber on plastic and two
    /// 125 mm front castors that swivel.
    /// </summary>
    public static PushedBuild LuggageTrolley => new(
        "luggage trolley", 25.0f, 1.0f, 0.6f, 1.1f,
        "Metal", 1.0f, 0.030f, 0.0015f,
        0f, 0f, 0f, 0f, 0f,
        new[]
        {
            Wheel(0.38f, 0.18f), Wheel(0.38f, -0.18f),
            Fixed(-0.30f, 0.26f, 0.25f, 0.05f, 1.0f), Fixed(-0.30f, -0.26f, 0.25f, 0.05f, 1.0f),
        },
        Panels: new[] { new BodyPanel("deck", "Metal", 6.0f, Plate(0.70f, 0.55f, 0.002f), 0.05f, 0f, Deck: true) });

    /// <summary>
    /// A hospital bed (estimates of a common one: 2,100 by 1,000 mm, 120 kg, a frame of 40 mm steel tube with a 2 mm
    /// wall, its mattress platform of 2 mm steel sections), on four 150 mm castors that swivel, as hospital beds'
    /// central-locking castors are.
    /// </summary>
    public static PushedBuild HospitalBed => new(
        "hospital bed", 120.0f, 2.1f, 1.0f, 0.6f,
        "Metal", 2.0f, 0.040f, 0.002f,
        0f, 0f, 0f, 0f, 0f,
        new[]
        {
            Bed(0.90f, 0.40f), Bed(0.90f, -0.40f), Bed(-0.90f, 0.40f), Bed(-0.90f, -0.40f),
        },
        Panels: new[] { new BodyPanel("platform", "Metal", 25.0f, Plate(1.9f, 0.85f, 0.002f), 0f, 0f, Deck: true) });

    /// <summary>Every pushed thing the lab and the game know, by a short key.</summary>
    public static IReadOnlyList<(string Key, PushedBuild Build)> All => new[]
    {
        ("cart", ShoppingCart), ("handtruck", HandTruck), ("bin", WheelieBin), ("flatbed", FlatBedTrolley),
        ("pram", Pram), ("luggage", LuggageTrolley), ("bed", HospitalBed),
    };

    /// <summary>The pushed thing of this key (<see cref="All"/>), or null.</summary>
    public static PushedBuild? Named(string? key)
    {
        foreach (var (k, build) in All)
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) return build;
        return null;
    }

    /// <summary>A placed thing's collider, metres: its width, height and length, x, y and z, as a prefab's are.</summary>
    public Vector3 ColliderSize => new(WidthMetres, HeightMetres, LengthMetres);

    private static ItemShape Plate(float along, float across, float thickness)
        => new(ItemShapeKind.Plate, new Vector3(along, across, thickness));

    /// <summary>A wheel on a fixed axle: no fork turns, and its bore's play on the axle stands for the swivel's.</summary>
    private static Caster Fixed(float along, float across, float diameter, float width, float wheelKg)
        => new(along, across, diameter, width, "Rubber", CastorTread.SoftRubber, "Plastic", wheelKg, 0f, Swivels: false, TrailMetres: 0f, PlayMetres: 0.0002f);

    private static Caster Bed(float along, float across)
        => new(along, across, 0.15f, 0.04f, "Rubber", CastorTread.SoftRubber, "Plastic", 0.5f, 0.4f, Swivels: true, TrailMetres: 0.045f, PlayMetres: 0.0002f);

    /// <summary>What presses a panel hanging from its hinge onto a seat at its far edge, leaning
    /// <paramref name="degrees"/> off the upright: its weight's moment about the hinge, sin(angle) L / 2, over L.</summary>
    private static float Leaning(float degrees) => MathF.Sin(degrees * MathF.PI / 180f) / 2f;

    private static Caster Wheel(float along, float across)
        => new(along, across, 0.125f, 0.032f, "Rubber", CastorTread.SoftRubber, "Plastic", 0.25f, 0.15f, Swivels: true,
               TrailMetres: 0.035f, PlayMetres: 0.0002f);
}
