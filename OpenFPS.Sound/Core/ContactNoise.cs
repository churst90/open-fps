using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// The sound of a contact that lasts (docs/PHYSICS_BOUNDARY.md 18.14): a thing dragged or sliding over a floor, a
/// thing rolling on it. Both are the two surfaces' roughness shaking the two bodies; what differs is how the roughness
/// gets in. Sliding injects a share of the rubbing's energy, measured (Le Bot, Bou-Chakra and Michon, Tribology
/// Letters 41 (2011) 47); rolling makes the round body follow the floor's texture through the contact's spring
/// (Thompson, Railway Noise and Vibration, 2009, chapters 5 and 6). Either way the vibration goes into the item's own
/// modes (<see cref="ItemModes"/>) and into the floor as a plate, each body radiates the share of its losses that is
/// radiation, and nothing here names an item: the materials, the shape and the contact's load and speed decide.
///
/// The result is a spectrum, not samples: each of the item's modes and each octave band of the floor and of the item
/// moving as a whole, as a pressure at a metre. <see cref="ContactNoiseVoice"/> plays it.
/// </summary>
public static class ContactNoise
{
    /// <summary>Octave band centres, Hz: the floor and the item's whole-body motion are carried in these.</summary>
    public static readonly float[] BandHz = { 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };

    public const int Bands = 7;

    // ── Sliding ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The anchor, Le Bot et al. 2011, Table 1: stainless steel sliders on 2 mm plates at Ra 5 µm and 6 cm/s injected
    /// 0.26 to 0.57 per cent of the friction power mu P V into vibration (p = 27-310 mW/m2 over their contact). The
    /// middle of that, at their thick 62 g slider and mu 0.5, is this many watts.
    /// </summary>
    public const float AnchorWatts = 0.004f * 0.5f * AnchorNewtons * AnchorSlipSpeed;
    public const float AnchorNewtons = 0.062f * OpenFPS.Physics.Earth.StandardGravity;
    public const float AnchorSlipSpeed = 0.06f;
    public const float AnchorRaMicrons = 5f;

    /// <summary>Roughness noise rises as 20 log (Ra^m V^n) (Ben Abdelounis, Le Bot, Perret-Liaudet and Zahouani,
    /// CFM 2007 and Wear 2010; Yokoi and Nakai): n 0.7 to 1, m 0.8 to 1.16. Power goes as twice each.</summary>
    public const float SpeedExponent = 0.83f;
    public const float RoughnessExponent = 1f;

    /// <summary>The injected power grows as the contact pressure to this power: Table 1's thick slider puts in
    /// eight to ten times the thin one's power at four times its mass.</summary>
    public const float LoadExponent = 0.57f;

    /// <summary>The measured range of speed and roughness. Outside it the law is not extrapolated: past the top
    /// speed the share of the friction power holds (power rises only as V), and roughness is held to the range
    /// (a concrete slab's 0.5 mm Ra is its trowel marks, not the asperities that rub).</summary>
    public const float MinSlipSpeed = 0.01f, MaxSlipSpeed = 0.12f;
    public const float MinRaMicrons = 1f, MaxRaMicrons = 15f;

    /// <summary>The most of the friction power that becomes vibration, whatever the law says outside its range.</summary>
    public const float MaxShare = 0.02f;

    /// <summary>The asperity shocks of a sliding contact last mostly under 1e-4 s (Dang, Perret-Liaudet, Scheibert
    /// and Le Bot, arXiv 1310.5252): the injection is flat up to a corner of about 1/(2 tau). That is stainless steel
    /// on stainless steel; a softer pair's shocks last longer, as a Hertz contact's time goes as E*^(-2/5) (Johnson,
    /// Contact Mechanics, 1985, 11.4), with the same impulse, so a soft pair loses its top rather than moving it down.</summary>
    public const float ShockSeconds = 1e-4f;

    /// <summary>The anchor's own pair, whose shocks last <see cref="ShockSeconds"/>.</summary>
    public const string AnchorMaterial = "StainlessSteel";

    /// <summary>The sliding contact's own damping, eta_c omega, s^-1: 550 to 5400 in Table 1, the geometric middle.
    /// It is spread over the body's area as eta_c S / A: a slider whose face is a sixth of it loses a sixth.</summary>
    public const float ContactDampingPerSecond = 1700f;

    // ── Rolling ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>A surface's profile is self-affine, its spectrum falling as q^-(1+2H) (Persson, J. Phys. Condens.
    /// Matter 17 (2005) R1); H about 0.8 for most surfaces.</summary>
    public const float Hurst = 0.8f;

    /// <summary>The longest wavelength the roughness grows to before its spectrum flattens, metres. An estimate:
    /// the table holds no profile spectra, only Ra.</summary>
    public const float RollOffMetres = 0.002f;

    /// <summary>A Gaussian profile's RMS height is 1.25 times its Ra.</summary>
    public const float RqPerRa = 1.25f;

    private static readonly float AirDensity = Air.Reference.Density;
    private static readonly float AirSpeed = AcousticConstants.SpeedOfSound;

    /// <summary>One of the item's modes as the contact drives it: note, its own loss with the support's, and the
    /// share of that which is radiation.</summary>
    public readonly record struct ModeLoss(float Hz, float Loss, float Radiation);

    /// <summary>
    /// What one item on one floor is, worked out once when the contact begins (the item's modes are the heavy part):
    /// the item's modes and the floor as a plate. Not per tick.
    /// </summary>
    public sealed record Pair
    {
        public required MaterialProperties Item { get; init; }
        public required MaterialProperties Floor { get; init; }
        public required float MassKg { get; init; }
        public required ItemShape Shape { get; init; }
        public required ModeLoss[] Modes { get; init; }
        /// <summary>Each band's modal density, modes per Hz.</summary>
        public required float[] ModalDensity { get; init; }
        /// <summary>The floor's point mobility, m/(N s): an infinite plate's 1/(8 sqrt(B m'')).</summary>
        public required float FloorMobility { get; init; }
        /// <summary>The share of the floor's vibration it radiates, each band.</summary>
        public required float[] FloorRadiation { get; init; }
        /// <summary>The face that meets the floor over the item's whole surface (S / A).</summary>
        public required float ContactFraction { get; init; }
        /// <summary>The item's own size as a sphere of its volume, metres.</summary>
        public required float RadiusMetres { get; init; }
        /// <summary>The pair's contact modulus E*, Pa.</summary>
        public required float ContactModulus { get; init; }
        /// <summary>Both surfaces' RMS height together, metres.</summary>
        public required float RqMetres { get; init; }
        /// <summary>Both surfaces' Ra together, micrometres.</summary>
        public required float RaMicrons { get; init; }
        /// <summary>The item's own wall as an infinite plate, m/(N s): the least its mobility is, however few of its
        /// modes were worked out.</summary>
        public required float WallMobility { get; init; }
        /// <summary>How long this pair's asperity shocks last, seconds.</summary>
        public required float ShockSeconds { get; init; }
    }

    /// <summary>
    /// One tick's sound: each of the item's modes, and each band of the floor and of the item moved as a whole, as
    /// an RMS pressure at a metre, Pa; with the loss each mode is held to while it is driven (sliding widens it).
    /// </summary>
    public sealed class Spectrum
    {
        public Spectrum(int modes)
        {
            ModePascals = new float[modes];
            ModeLoss = new float[modes];
            BandPascals = new float[Bands];
        }

        public float[] ModePascals { get; }
        public float[] ModeLoss { get; }
        public float[] BandPascals { get; }

        /// <summary>The whole as a sound pressure level at a metre, dB.</summary>
        public float LevelDb
        {
            get
            {
                double sum = 0;
                foreach (float p in ModePascals) sum += (double)p * p;
                foreach (float p in BandPascals) sum += (double)p * p;
                return sum <= 0 ? 0f : (float)(10.0 * Math.Log10(sum / (20e-6 * 20e-6)));
            }
        }

        public void Clear()
        {
            Array.Clear(ModePascals);
            Array.Clear(BandPascals);
        }
    }

    /// <summary>
    /// An item of this material, mass and shape resting on a floor of this material and thickness. The floor is a
    /// plate as thick as <paramref name="floorThicknessMetres"/>, or its material's own built thickness when it has
    /// one. Heavy (the item's modes): build it when the contact begins, off the thread that places sounds.
    /// </summary>
    public static Pair Prepare(MaterialProperties item, float massKg, ItemShape shape,
                               MaterialProperties floor, float floorThicknessMetres,
                               MaterialProperties? beneath = null, int seed = 0,
                               float gravity = OpenFPS.Physics.Earth.StandardGravity)
    {
        float mass = MathF.Max(0.01f, massKg);
        // It lies on the floor on a few points under its weight, as a dropped thing does (ItemModes.Landed, 18.21): the
        // same law, so a scrape or a roll rings as long as the drop of the same thing, at the map's gravity.
        var modes = ItemModes.Landed(item, shape, mass, floor, floorThicknessMetres, mass * gravity, 0f, mass, seed, out _);
        var losses = new ModeLoss[modes.Count];
        var density = new float[Bands];
        for (int i = 0; i < modes.Count; i++)
        {
            var mode = modes[i];
            // The mode's loss is the material's, the support's and radiation's; the radiation share is the part the air
            // takes, the share of its vibration that becomes sound.
            float radiation = Math.Clamp(mode.RadiationLoss / MathF.Max(1e-6f, mode.Loss), 0f, 1f);
            losses[i] = new ModeLoss(mode.Hz, mode.Loss, radiation);
            int band = BandOf(mode.Hz);
            if (band >= 0) density[band] += 1f / BandWidth(band);
        }

        // The floor as an infinite plate (Cremer, Heckl and Petersson, Structure-Borne Sound, 3rd ed., 2005, 5.3). A
        // porous floor (a carpet) is a covering: it makes the contact, and the structure under it is the plate. With
        // nothing known under it, none of it radiates; a pile as a plate of its own was a light membrane, 97 dB under
        // a rolled drum.
        bool covering = floor.Porous;
        var plate = covering && beneath is { } under ? under : floor;
        float h = plate.BuiltThicknessMetres > 0f ? plate.BuiltThicknessMetres : MathF.Max(0.005f, floorThicknessMetres);
        float e = MathF.Max(1e5f, plate.YoungsModulusGPa * 1e9f);
        float nu = plate.Poisson;
        float bending = e * h * h * h / (12f * (1f - nu * nu));
        float surface = MathF.Max(1f, plate.DensityKgM3) * h;
        float mobility = 1f / (8f * MathF.Sqrt(bending * surface));
        float coincidence = AirSpeed * AirSpeed / MathF.Tau * MathF.Sqrt(surface / bending);
        var floorRadiation = new float[Bands];
        for (int b = 0; b < Bands; b++)
        {
            float hz = BandHz[b], omega = MathF.Tau * hz;
            float loss = plate.LossAt(hz) + PanelAcoustics.MountedLoss;
            // Below coincidence a point-driven plate radiates from its near field only, P = rho F^2 / (2 pi c m''^2)
            // (Cremer and Heckl, 6.6); above it the free bending waves radiate with an efficiency near one.
            float nearField = AirDensity / (MathF.Tau * AirSpeed * surface * surface * mobility);
            float resonant = 0f;
            if (hz > coincidence)
            {
                float sigma = MathF.Min(3f, 1f / MathF.Sqrt(1f - coincidence / hz));
                float eta = AirDensity * AirSpeed * sigma / (omega * surface);
                resonant = eta / (eta + loss);
            }
            floorRadiation[b] = covering && beneath is null ? 0f : Math.Clamp(MathF.Max(nearField, resonant), 0f, 1f);
        }

        // The face that meets the floor, over the whole surface: a box on one face, a long thing on its side.
        var size = shape.IsDeclared ? shape.Size : new System.Numerics.Vector3(MathF.Cbrt(mass / MathF.Max(1f, item.DensityKgM3)));
        float a = MathF.Abs(size.X), bSide = MathF.Abs(size.Y), c = MathF.Abs(size.Z);
        float area = 2f * (a * bSide + bSide * c + a * c);
        float longSide = MathF.Max(a, MathF.Max(bSide, c)), shortSide = MathF.Min(a, MathF.Min(bSide, c));
        float face = longSide * (a + bSide + c - longSide - shortSide);
        float volume = a * bSide * c;

        // A covering's own roughness is its pile, which is the soft layer itself, not a profile to climb: what the item
        // follows through it is the structure's unevenness.
        var texture = covering && beneath is { } slab ? slab : floor;
        float ra = MathF.Sqrt(Sq(item.RoughnessMm) + Sq(texture.RoughnessMm)) * 1000f;

        // A finite body's mobility averaged over frequency is its infinite counterpart's (Cremer and Heckl, 5.4): the
        // wall where it is struck, a shell's or a tube's own, a solid's least side. The modes worked out are the
        // lowest few, so counted alone they made a thin drum's top bands as stiff as a block.
        bool hollow = shape.Kind is ItemShapeKind.Tube or ItemShapeKind.Shell;
        float wall = shape.WallMetres > 0f ? shape.WallMetres
                   : hollow ? mass / (MathF.Max(1f, item.DensityKgM3) * MathF.Max(1e-4f, area))
                   : MathF.Max(1e-3f, shortSide);
        float itemE = MathF.Max(1e5f, item.YoungsModulusGPa * 1e9f);
        float itemBending = itemE * wall * wall * wall / (12f * (1f - item.Poisson * item.Poisson));
        float wallMobility = 1f / (8f * MathF.Sqrt(itemBending * MathF.Max(1f, item.DensityKgM3) * wall));
        var anchor = AcousticRegistry.GetProperties(AnchorMaterial);
        float eStar = ContactModulusOf(item, floor);
        return new Pair
        {
            Item = item, Floor = floor, MassKg = mass, Shape = shape, Modes = losses, ModalDensity = density,
            FloorMobility = mobility, FloorRadiation = floorRadiation,
            ContactFraction = Math.Clamp(face / MathF.Max(1e-6f, area), 0f, 0.5f),
            RadiusMetres = MathF.Cbrt(3f * volume / (4f * MathF.PI)),
            ContactModulus = eStar,
            WallMobility = wallMobility,
            ShockSeconds = ShockSeconds * MathF.Pow(ContactModulusOf(anchor, anchor) / eStar, 0.4f),
            RaMicrons = ra,
            RqMetres = RqPerRa * ra * 1e-6f,
        };
    }

    /// <summary>
    /// The power a sliding contact puts into vibration, W: the anchor scaled by load, speed and roughness inside the
    /// measured range, and never more than <see cref="MaxShare"/> of the friction power mu N V.
    /// </summary>
    public static float SlidingWatts(Pair pair, float normalNewtons, float slipSpeed, float friction)
    {
        if (!(normalNewtons > 0f) || !(slipSpeed > 0f)) return 0f;
        float held = Math.Clamp(slipSpeed, MinSlipSpeed, MaxSlipSpeed);
        float ra = Math.Clamp(pair.RaMicrons, MinRaMicrons, MaxRaMicrons);
        float watts = AnchorWatts
                      * MathF.Pow(normalNewtons / AnchorNewtons, LoadExponent)
                      * MathF.Pow(held / AnchorSlipSpeed, 2f * SpeedExponent)
                      * (slipSpeed / held)
                      * MathF.Pow(ra / AnchorRaMicrons, 2f * RoughnessExponent);
        return MathF.Min(watts, MaxShare * MathF.Max(0f, friction) * normalNewtons * slipSpeed);
    }

    /// <summary>
    /// One tick of a contact: <paramref name="slipSpeed"/> of rubbing and <paramref name="rollSpeed"/> of rolling (a
    /// round thing whose contact does not slip), under <paramref name="normalNewtons"/>. A rolling item touches the
    /// floor over a line <paramref name="rollLengthMetres"/> long at radius <paramref name="rollRadiusMetres"/>, or a
    /// point when the length is zero. Writes the pressures into <paramref name="into"/>.
    /// </summary>
    public static void Hear(Pair pair, float normalNewtons, float slipSpeed, float rollSpeed, float friction,
                            float rollRadiusMetres, float rollLengthMetres, Spectrum into)
    {
        into.Clear();
        float slideWatts = SlidingWatts(pair, normalNewtons, slipSpeed, friction);
        float m = pair.MassKg;

        // Sliding: the injected power spread over the bands as the shocks' spectrum, then between the bodies by
        // their mobilities, as a force would share it (Cremer and Heckl, 5.7: P = F^2 Re Y). The anchor's spectrum
        // holds the measured power; this pair's shocks carry the same impulse, so a longer one has less on top.
        Span<float> slideForce = stackalloc float[Bands];
        if (slideWatts > 0f)
        {
            Span<float> weight = stackalloc float[Bands];
            float total = 0f;
            for (int b = 0; b < Bands; b++)
            {
                float spectrum = ItemModes.ForceSpectrum(BandHz[b], 2f * pair.ShockSeconds);
                float measured = ItemModes.ForceSpectrum(BandHz[b], 2f * ShockSeconds);
                weight[b] = BandWidth(b) * spectrum * spectrum;
                total += BandWidth(b) * measured * measured;
            }
            for (int b = 0; b < Bands; b++)
            {
                float watts = slideWatts * weight[b] / total;
                float mobility = ItemMobility(pair, b) + pair.FloorMobility;
                slideForce[b] = MathF.Sqrt(watts / mobility);
            }
        }

        // Rolling: the roughness in each band, at the wavelength the speed turns it into, made a force by the series
        // of the item's mass, the contact's spring and the floor (Thompson, 5.2 and 5.5). The force can pull no
        // harder than the weight presses: past that the item leaves the floor and the roughness is not followed.
        Span<float> rollForce = stackalloc float[Bands];
        Span<float> rollVelocity = stackalloc float[Bands];
        if (rollSpeed > 0.005f && normalNewtons > 0f)
        {
            var (halfWidth, stiffness) = Contact(pair, normalNewtons, rollRadiusMetres, rollLengthMetres);
            float sumSquares = 0f;
            for (int b = 0; b < Bands; b++)
            {
                float hz = BandHz[b], omega = MathF.Tau * hz;
                float q = MathF.Tau * hz / rollSpeed;
                float height = MathF.Sqrt(Roughness(pair.RqMetres, q / Root2, q * Root2));
                // The patch averages away what is shorter than it (Ford and Thompson, J. Sound Vib. 293 (2006) 237;
                // Thompson 2003, J. Sound Vib. 267, 523): a smooth fit to the patch's own filter, falling as (q b)^-3.
                float qb = q * halfWidth;
                float filter = 1f / MathF.Sqrt(1f + MathF.PI / 8f * qb * qb * qb);
                float velocity = omega * height * filter;
                float reactance = omega / stiffness - 1f / (omega * m);
                float resistance = ItemMobility(pair, b) + pair.FloorMobility;
                rollForce[b] = velocity / MathF.Sqrt(reactance * reactance + resistance * resistance);
                sumSquares += rollForce[b] * rollForce[b];
            }
            if (sumSquares > normalNewtons * normalNewtons)
            {
                float scale = normalNewtons / MathF.Sqrt(sumSquares);
                for (int b = 0; b < Bands; b++) rollForce[b] *= scale;
            }
            for (int b = 0; b < Bands; b++) rollVelocity[b] = rollForce[b] / (MathF.Tau * BandHz[b] * m);
        }

        // Each band's force drives the floor, the item's modes in that band, and (rolling) the item as a whole.
        float slideDamping = slideWatts > 0f ? ContactDampingPerSecond * pair.ContactFraction : 0f;
        float surface = 4f * MathF.PI * pair.RadiusMetres * pair.RadiusMetres;
        for (int b = 0; b < Bands; b++)
        {
            float squared = slideForce[b] * slideForce[b] + rollForce[b] * rollForce[b];
            if (squared <= 0f) continue;
            float floorWatts = squared * pair.FloorMobility * pair.FloorRadiation[b];

            // The item moved as a whole is an oscillating sphere of its size, (k a)^4 / (4 + (k a)^4) (Fahy, Sound and
            // Structural Vibration, 2nd ed., 4.5).
            float ka = MathF.Tau * BandHz[b] / AirSpeed * pair.RadiusMetres;
            float ka4 = ka * ka * ka * ka;
            float bodyWatts = AirDensity * AirSpeed * surface * ka4 / (4f + ka4) * rollVelocity[b] * rollVelocity[b];
            into.BandPascals[b] = Pascals(floorWatts + bodyWatts);
        }

        // The modes: a band's power into the item is F^2 n / (4 M), shared among the modes in it; each radiates its
        // share of its loss, the sliding contact's damping added to the loss while it slides.
        for (int i = 0; i < pair.Modes.Length; i++)
        {
            var mode = pair.Modes[i];
            int b = BandOf(mode.Hz);
            if (b < 0) continue;
            float squared = slideForce[b] * slideForce[b] + rollForce[b] * rollForce[b];
            float perMode = squared / (4f * m * BandWidth(b));
            float contact = slideDamping / (MathF.Tau * mode.Hz);
            float loss = mode.Loss + contact;
            float radiated = mode.Radiation * mode.Loss / loss;
            into.ModePascals[i] = Pascals(perMode * radiated);
            into.ModeLoss[i] = loss;
        }
    }

    /// <summary>The pressure at a metre of a source of this power on a floor, radiating into a half space, Pa:
    /// p^2 = rho c W / (2 pi r^2).</summary>
    public static float Pascals(float watts) => MathF.Sqrt(MathF.Max(0f, watts) * AirDensity * AirSpeed / MathF.Tau);

    /// <summary>
    /// The pair's contact under this load: the patch's half-width in the rolling direction, m, and its spring, N/m.
    /// A line contact (a cylinder on its side): b = sqrt(4 F' R / (pi E*)) and k about pi E* L / 4; a point contact
    /// (a ball): a = (3 F R / (4 E*))^(1/3) and k = 2 E* a (Johnson, Contact Mechanics, 1985, 4.2 and 4.3).
    /// </summary>
    public static (float HalfWidth, float Stiffness) Contact(Pair pair, float normalNewtons, float radiusMetres,
                                                             float lengthMetres)
    {
        float r = MathF.Max(0.001f, radiusMetres);
        float eStar = pair.ContactModulus;
        if (lengthMetres > 0f)
        {
            float perLength = normalNewtons / lengthMetres;
            float half = MathF.Sqrt(4f * perLength * r / (MathF.PI * eStar));
            return (half, MathF.PI * eStar * lengthMetres / 4f);
        }
        float a = MathF.Cbrt(3f * normalNewtons * r / (4f * eStar));
        return (a, 2f * eStar * a);
    }

    /// <summary>
    /// The profile's height variance between two wavenumbers, m^2: flat to the roll-off, falling as q^-(1+2H) past it,
    /// the whole adding up to Rq^2.
    /// </summary>
    public static float Roughness(float rq, float qLow, float qHigh)
    {
        float q0 = MathF.Tau / RollOffMetres;
        float twoH = 2f * Hurst;
        // C0 q0 (1 + 1/(2H)) = Rq^2.
        float c0q0 = rq * rq / (1f + 1f / twoH);
        float variance = 0f;
        if (qLow < q0) variance += c0q0 * (MathF.Min(qHigh, q0) - qLow) / q0;
        if (qHigh > q0)
        {
            float from = MathF.Max(qLow, q0);
            variance += c0q0 / twoH * (MathF.Pow(q0 / from, twoH) - MathF.Pow(q0 / qHigh, twoH));
        }
        return MathF.Max(0f, variance);
    }

    /// <summary>The pair's contact modulus, 1/E* = (1 - nu1^2)/E1 + (1 - nu2^2)/E2, Pa, from each one's modulus
    /// across its grain (wood meets the floor on its side).</summary>
    public static float ContactModulusOf(MaterialProperties a, MaterialProperties b)
    {
        float ea = MathF.Max(1e5f, a.AcrossGrainGPa * 1e9f), eb = MathF.Max(1e5f, b.AcrossGrainGPa * 1e9f);
        return 1f / ((1f - a.Poisson * a.Poisson) / ea + (1f - b.Poisson * b.Poisson) / eb);
    }

    /// <summary>The item's mobility in a band, averaged over its modes: n / (4 M) (Cremer and Heckl, 5.4), and never
    /// less than its wall's.</summary>
    private static float ItemMobility(Pair pair, int band)
        => MathF.Max(pair.ModalDensity[band] / (4f * pair.MassKg), pair.WallMobility);

    /// <summary>The octave a note falls in, or -1 outside them.</summary>
    public static int BandOf(float hz)
    {
        for (int b = 0; b < Bands; b++)
            if (hz >= BandHz[b] / Root2 && hz < BandHz[b] * Root2) return b;
        return -1;
    }

    /// <summary>An octave's width, Hz.</summary>
    public static float BandWidth(int band) => BandHz[band] / Root2;

    private static readonly float Root2 = MathF.Sqrt(2f);

    private static float Sq(float x) => x * x;
}
