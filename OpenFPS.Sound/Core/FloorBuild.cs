using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>What is under a floor: the ground itself, or an air space.</summary>
public enum FloorUnder : byte
{
    /// <summary>Air, with whatever ceiling the build hangs under it.</summary>
    Air = 0,
    /// <summary>The ground, a compact sub-base under a slab.</summary>
    Ground = 1,
}

/// <summary>
/// A floor as it is built (docs/CONTACT_IN_TIME.md stage 2): the deck or slab as a plate between its supports, the
/// joists under a timber deck as beams carrying it, and what is under it. The lab names a build per case; the solver
/// has one rule for every floor and never looks at a material's name.
///
/// The deck is a simply supported plate between joists or walls, its modes from Leissa's plate law (Vibration of
/// Plates, NASA SP-160, 1969, chapter 4), the same law ItemModes uses. A timber floor's joists are simply supported
/// beams carrying one bay of deck and ceiling, their modes from Rayleigh (The Theory of Sound, Vol. I, section 170;
/// Blevins, Formulas for Natural Frequency and Mode Shape, 1979, Table 8-1) with f_n = n^2 pi / (2 L^2)
/// sqrt(E I / m'). The deck and joists are the two families of modes the contact force drives.
///
/// What the floor loses besides its material: a deck or a suspended slab loses a bending wave across its edges into
/// the floor around it, Lyon and DeJong's edge loss (Theory and Application of Statistical Energy Analysis, 1995,
/// section 11.4); a slab on the ground loses its bending wave into the soil as a half-space takes it, the impedance
/// rho c per unit area, with the ground's 1,800 kg/m3 (estimate for a compact sub-base) and 150 m/s wave speed Amick
/// and Monteiro assume for a slab-on-grade (SPIE 5933, 2005). Their 100 to 150 mm slab is the ground build's slab, and
/// below 100 Hz its wavelength in the soil is longer than the slab is thick, so the ground, not the slab, carries the
/// wave. Joints and the rest of the building add the damping measured on real floors: about 2 % of critical on bare
/// timber floors (SR079, The vibration performance of timber floors, BRANZ, 1998, section 3.3) and 2 to 5 % on
/// reinforced concrete floors (Structure Magazine, "Vibration of Reinforced Concrete Floor Systems", 2015, after ATC
/// 1999); 2 % is a loss factor of 0.04 here.
///
/// Dimensions are the common open figures: a 16 mm OSB deck on 38 x 235 mm joists at 400 mm centres, screwed at
/// 300 mm (Nightingale and Bosmans, "Vibration response of lightweight wood frame building elements", Building
/// Acoustics 6 (1999) 269, section 2); a 4.2 m joist span as SR079's test floor; a 120 mm slab on the ground, in
/// Amick and Monteiro's 100 to 150 mm; a 200 mm suspended slab on 9 m, in the 150 to 250 mm upper-floor range, the
/// span an estimate. ModeCap, ContactAcross and MinHz are stage 1's panel, which ItemModes cut at 40 Hz and twelve
/// modes; every built floor uses their defaults.
/// </summary>
public readonly record struct FloorBuild(
    MaterialProperties Deck, float DeckThickness, float Span, float Width, FloorUnder Under,
    float JoistWidth, float JoistDepth, float JoistSpacing, float CeilingKgM2, float StructureLoss,
    int ModeCap = 24, float ContactAcross = 0.5f, float MinHz = 0f)
{
    /// <summary>The most floor modes carried: two dozen is enough for the lowest floor notes and their board modes,
    /// and keeps the solver's cost near twice stage 1's.</summary>
    public const int MaxModes = 24;

    /// <summary>The ground's density and wave speed under a slab on the ground, kg/m3 and m/s (estimate, and Amick
    /// and Monteiro's 150 m/s).</summary>
    public const float SoilDensityKgM3 = 1800f, SoilWaveSpeed = 150f;

    // Hertz and the air: the same constants ItemModes carries, named here so the floor's law is whole in one file.
    private static readonly float AirDensity = Air.Reference.Density;
    private static readonly float AirSpeed = AcousticConstants.SpeedOfSound;

    /// <summary>A floor with joists under its deck.</summary>
    public bool Joisted => JoistSpacing > 0f && JoistDepth > 0f;

    /// <summary>The length of floor the contact line crosses, metres.</summary>
    public float Length => MathF.Max(0.1f, Span);

    /// <summary>Stage 1's floor: one panel of the material, its edges the only way out.</summary>
    public static FloorBuild Plate(MaterialProperties material, float width, float height, float thickness)
        => new(material, thickness, height, width, FloorUnder.Air, 0f, 0f, 0f, 0f, 0f,
               ModeCap: 12, ContactAcross: 0.37f, MinHz: 40f);

    /// <summary>A timber floor: a deck plate over joists at <paramref name="spacing"/>, with the ceiling's weight
    /// and the build's own damping.</summary>
    public static FloorBuild Joists(MaterialProperties material, float span, float spacing, float joistWidth,
                                    float joistDepth, float deckThickness, float ceilingKgM2, float structureLoss)
        => new(material, deckThickness, span, spacing, FloorUnder.Air,
               joistWidth, joistDepth, spacing, ceilingKgM2, structureLoss);

    /// <summary>A slab, on the ground or over an air space.</summary>
    public static FloorBuild Slab(MaterialProperties material, float span, float width, float thickness,
                                  FloorUnder under, float structureLoss)
        => new(material, thickness, span, width, under, 0f, 0f, 0f, 0f, structureLoss);

    /// <summary>The floor's lowest note, Hz: the joists' first bending mode, or a slab's first plate mode.</summary>
    public float FundamentalHz
    {
        get
        {
            float e = MathF.Max(1e5f, Deck.YoungsModulusGPa * 1e9f), rho = MathF.Max(1f, Deck.DensityKgM3);
            if (Joisted)
            {
                double inertia = MathF.Max(0.001f, JoistWidth) * Math.Pow(MathF.Max(0.001f, JoistDepth), 3) / 12.0;
                double perLength = JoistMassPerMetre();
                return perLength <= 0 ? 0
                    : (float)(Math.PI / (2 * Span * Span) * Math.Sqrt(e * inertia / perLength));
            }
            var (longSide, middle) = Sides();
            return 0.4755f * MathF.Max(0.0002f, DeckThickness) * MathF.Sqrt(e / rho)
                   * (1f / (longSide * longSide) + 1f / (middle * middle));
        }
    }

    /// <summary>The deck's first mode between its supports, Hz: the board's own note over the joists, or a slab's
    /// first mode; zero for no deck.</summary>
    public float DeckFundamentalHz
    {
        get
        {
            if (DeckThickness <= 0f) return 0f;
            var (a, b) = DeckBay();
            float e = MathF.Max(1e5f, Deck.YoungsModulusGPa * 1e9f), rho = MathF.Max(1f, Deck.DensityKgM3);
            return 0.4755f * MathF.Max(0.0002f, DeckThickness) * MathF.Sqrt(e / rho)
                   * (1f / (a * a) + 1f / (b * b));
        }
    }

    /// <summary>
    /// The floor's modes at the points along the contact line, as fractions of the floor's length. The deck or slab
    /// moves at these points; the joists move with the bay they carry. <paramref name="across"/> is the point's
    /// position across the bay or slab, a fraction.
    /// </summary>
    public List<ItemModes.BodyMode> Modes(ReadOnlySpan<float> along, float across, int seed)
    {
        var modes = new List<ItemModes.BodyMode>(MaxModes);
        var rng = new Random(seed);
        if (Joisted)
        {
            JoistModes(modes, along, rng);
            DeckModes(modes, along, across, rng);
        }
        else
        {
            PlateModes(modes, along, across, rng);
        }
        modes.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        int cap = Math.Clamp(ModeCap, 1, MaxModes);
        if (modes.Count > cap) modes.RemoveRange(cap, modes.Count - cap);
        return modes;
    }

    /// <summary>The longest ring of any floor mode the contact can drive, seconds: T60 = 2.2 / (loss * Hz),
    /// the 60 dB decay of a mode with that loss and note.</summary>
    public float LongestRing(ReadOnlySpan<float> along, float across, int seed)
    {
        double longest = 0;
        foreach (var mode in Modes(along, across, seed))
        {
            bool driven = false;
            foreach (float shape in mode.Shape)
                if (MathF.Abs(shape) > 1e-6f) { driven = true; break; }
            if (!driven || mode.Loss <= 0f || mode.Hz <= 0f) continue;
            longest = Math.Max(longest, 2.2 / (mode.Loss * mode.Hz));
        }
        return (float)longest;
    }

    /// <summary>One mode's shape at each sample point: a plate's 2 sin(m pi u) sin(n pi v), mean square one over
    /// the surface, or a simply supported beam's sqrt 2 sin(n pi u), mean square one along it.</summary>
    private void JoistModes(List<ItemModes.BodyMode> modes, ReadOnlySpan<float> along, Random rng)
    {
        float e = MathF.Max(1e5f, Deck.YoungsModulusGPa * 1e9f), rho = MathF.Max(1f, Deck.DensityKgM3);
        float width = MathF.Max(0.001f, JoistWidth), depth = MathF.Max(0.001f, JoistDepth);
        float perLength = JoistMassPerMetre();
        double inertia = width * Math.Pow(depth, 3) / 12.0;
        if (inertia <= 0 || perLength <= 0) return;
        double mass = perLength * Length, area = 2 * MathF.Max(0.01f, JoistSpacing) * Length;
        float fc = WallTransmission.CriticalHz(e, rho, MathF.Max(0.0002f, DeckThickness));
        for (int n = 1; n <= 12; n++)
        {
            double hz = n * n * Math.PI / (2 * Length * Length) * Math.Sqrt(e * inertia / perLength);
            if (hz > ItemModes.MaxHz) break;
            float hzf = (float)hz * (1f + 0.004f * (float)(rng.NextDouble() * 2 - 1));
            float sigma = PlateSigma(hzf, fc, JoistSpacing, Length)
                          * Dipole(hzf, MathF.Min(JoistSpacing, Length) * 0.5f);
            float radiating = sigma * (float)area;
            float far = AirDensity * AirSpeed * radiating / (MathF.Tau * hzf * (float)mass);
            var shape = new float[along.Length];
            for (int p = 0; p < shape.Length; p++) shape[p] = 1.41421356f * MathF.Sin(n * MathF.PI * along[p]);
            modes.Add(new ItemModes.BodyMode(hzf, (float)mass,
                MathF.Max(1e-5f, Deck.LossAt(hzf) + StructureLoss + far), far, radiating, shape));
        }
    }

    /// <summary>The deck between the joists or walls, its own plate modes, with the edge loss that carries them
    /// into the joists and the floor beyond.</summary>
    private void DeckModes(List<ItemModes.BodyMode> modes, ReadOnlySpan<float> along, float across, Random rng)
    {
        var (a, b) = DeckBay();
        PlateModes(modes, along, across, rng, a, b, edge: true);
    }

    /// <summary>A slab's plate modes, losing into the ground or across its edges.</summary>
    private void PlateModes(List<ItemModes.BodyMode> modes, ReadOnlySpan<float> along, float across, Random rng)
    {
        var (a, b) = Sides();
        PlateModes(modes, along, across, rng, a, b, edge: Under != FloorUnder.Ground);
    }

    private void PlateModes(List<ItemModes.BodyMode> modes, ReadOnlySpan<float> along, float across, Random rng,
                            float a, float b, bool edge)
    {
        float rho = MathF.Max(1f, Deck.DensityKgM3), e = MathF.Max(1e5f, Deck.YoungsModulusGPa * 1e9f);
        float t = MathF.Max(0.0002f, DeckThickness);
        if (e <= 0f || t <= 0f || a <= 0f || b <= 0f) return;
        float scale = 0.4755f * t * MathF.Sqrt(e / rho);
        float fc = WallTransmission.CriticalHz(e, rho, t);
        float modal = rho * t * a * b / 4f;
        float area = 2f * a * b;
        var found = new List<(float Hz, int M, int N)>();
        for (int m = 1; m <= 20; m++)
            for (int n = 1; n <= 20; n++)
            {
                float hz = scale * (m * m / (a * a) + n * n / (b * b));
                if (hz > ItemModes.MaxHz) break;
                if (hz < MinHz) continue;
                found.Add((hz, m, n));
            }
        found.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        foreach (var (hz0, m, n) in found)
        {
            if (modes.Count >= MaxModes) break;
            float hz = hz0 * (1f + 0.004f * (float)(rng.NextDouble() * 2 - 1));
            float sigma = PlateSigma(hz, fc, a, b) * Dipole(hz, MathF.Min(a, b) * 0.5f);
            float radiating = sigma * area;
            float far = AirDensity * AirSpeed * radiating / (MathF.Tau * hz * MathF.Max(1e-4f, modal));
            float loss = Deck.LossAt(hz) + StructureLoss + far
                         + (edge ? EdgeLoss(a, b, t, hz) : GroundLoss(hz));
            var shape = new float[along.Length];
            for (int p = 0; p < shape.Length; p++)
                shape[p] = 2f * MathF.Sin(m * MathF.PI * along[p]) * MathF.Sin(n * MathF.PI * across);
            modes.Add(new ItemModes.BodyMode(hz, MathF.Max(1e-4f, modal), MathF.Max(1e-5f, loss),
                far, radiating, shape));
        }
    }

    private float JoistMassPerMetre()
    {
        float rho = MathF.Max(1f, Deck.DensityKgM3);
        float joist = MathF.Max(0.001f, JoistWidth) * MathF.Max(0.001f, JoistDepth);
        float deck = MathF.Max(0f, DeckThickness) * MathF.Max(0.01f, JoistSpacing);
        return rho * (joist + deck) + MathF.Max(0f, CeilingKgM2) * MathF.Max(0.01f, JoistSpacing);
    }

    private (float Across, float Along) DeckBay()
    {
        float across = Joisted ? MathF.Max(0.02f, JoistSpacing) : MathF.Max(0.02f, Width);
        float along = MathF.Max(0.02f, Span);
        return (across, along);
    }

    private (float Long, float Middle) Sides()
    {
        float a = MathF.Max(0.02f, Width), b = MathF.Max(0.02f, Span);
        return (MathF.Max(a, b), MathF.Min(a, b));
    }

    /// <summary>
    /// What a slab loses into the ground as a loss factor: a bending wave more than a wavelength deep meets the soil
    /// as a half-space, whose impedance per unit area is rho c, so the modal loss is rho_s c_s / (omega m'') (Richart,
    /// Hall and Woods, Vibrations of Soils and Foundations, 1970, chapter 4; Amick and Monteiro 2005 for the
    /// slab-on-grade picture). It falls with frequency, so a slab on the ground answers a low note least.
    /// </summary>
    private float GroundLoss(float hz)
    {
        float perArea = MathF.Max(1f, Deck.DensityKgM3) * MathF.Max(0.0002f, DeckThickness);
        return SoilDensityKgM3 * SoilWaveSpeed / (MathF.Tau * MathF.Max(1f, hz) * perArea);
    }

    /// <summary>
    /// What a floor panel loses across its edges: the floor goes on past the panel, so a bending wave that reaches an
    /// edge walks on instead of coming back. Power leaving a plate of area S across edges of length L is the loss
    /// c_g L / (pi omega S) (Lyon and DeJong, Theory and Application of Statistical Energy Analysis, 1995, section
    /// 11.4, with the whole wave passing), c_g twice the bending wave speed, sqrt(omega) (B / m'')^(1/4).
    /// </summary>
    private float EdgeLoss(float a, float b, float thickness, float hz)
    {
        double e = Math.Max(1e5, Deck.YoungsModulusGPa * 1e9), nu = Deck.Poisson;
        double bending = e * thickness * thickness * thickness / (12 * (1 - nu * nu));
        double perArea = Math.Max(1, Deck.DensityKgM3) * thickness;
        double omega = Math.Tau * Math.Max(1, hz);
        double group = 2 * Math.Sqrt(omega) * Math.Pow(bending / perArea, 0.25);
        return (float)(group * 2 * (a + b) / (Math.PI * omega * a * b));
    }

    /// <summary>A free plate's two faces cancel towards a dipole until its edges are a wavelength apart; the same
    /// factor ItemModes puts under Maidanik's radiation efficiency (Fahy, Sound and Structural Vibration, 2nd ed.,
    /// section 4.5; Morse and Ingard, Theoretical Acoustics, 1968, chapter 7).</summary>
    private static float Dipole(float hz, float a)
    {
        float x = MathF.Tau * hz / AirSpeed * MathF.Max(1e-4f, a);
        return x * x / (1f + x * x);
    }

    /// <summary>
    /// A simply supported plate's radiation efficiency: Maidanik's edge and corner radiation below coincidence, about
    /// one above it (Maidanik, J. Acoust. Soc. Am. 34 (1962) 809; Leppington, Broadbent and Heron, J. Sound Vib. 61
    /// (1978) 1), the same law ItemModes uses.
    /// </summary>
    private static float PlateSigma(float f, float fc, float a, float b)
    {
        if (!(fc > 0f) || float.IsInfinity(fc)) return 1f;
        float lc = AirSpeed / fc, area = a * b, perimeter = 2f * (a + b);
        if (f >= fc)
        {
            float above = 1f / MathF.Sqrt(MathF.Max(1e-3f, 1f - fc / f));
            float near = MathF.Sqrt(a / lc) + MathF.Sqrt(b / lc);
            return MathF.Min(above, near);
        }
        float alpha = MathF.Sqrt(f / fc);
        float g1 = f < fc / 2f ? 4f / MathF.Pow(MathF.PI, 4f) * (1f - 2f * alpha * alpha)
                                  / (alpha * MathF.Sqrt(1f - alpha * alpha)) : 0f;
        float g2 = ((1f - alpha * alpha) * MathF.Log((1f + alpha) / (1f - alpha)) + 2f * alpha)
                   / (4f * MathF.PI * MathF.PI * MathF.Pow(1f - alpha * alpha, 1.5f));
        float sigma = lc * lc / area * g1 + perimeter * lc / area * g2;
        return Math.Clamp(sigma, 1e-5f, MathF.Sqrt(a / lc) + MathF.Sqrt(b / lc));
    }
}
