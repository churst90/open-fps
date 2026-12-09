using System.Collections.Generic;
using System.Numerics;
using OpenFPS.Materials;

namespace OpenFPS.Acoustics;

/// <summary>
/// The shape an item declares (docs/MATTER.md 7.2's struck shapes, carried by the item rather than by its
/// prefab name): a compact block, a solid bar or rod, a tube or pipe, a thin sheet, a cylindrical shell or a
/// hollow box.
/// Append only: the value is on the wire.
/// </summary>
public enum ItemShapeKind : byte
{
    /// <summary>Nothing declared: the item falls and rings as the cube of its mass at its material's density.</summary>
    Unspecified = 0,
    /// <summary>A compact solid: a box, a brick, a lump.</summary>
    Block,
    /// <summary>A solid bar or rod: length and a rectangular cross-section.</summary>
    Bar,
    /// <summary>A tube or pipe: length, outer diameter and wall.</summary>
    Tube,
    /// <summary>A thin sheet or plate: width, height and thickness.</summary>
    Plate,
    /// <summary>A closed cylindrical shell: a bottle, a can, a jar. Length, outer diameter and wall.</summary>
    Shell,
    /// <summary>A hollow box of thin walls: a plastic case, a carton, a crate. Its three outer sides and wall.</summary>
    Box,
}

/// <summary>
/// An item's declared shape and its full outer extents, metres. The extents are the item's box in its own
/// axes; each law below sorts them, so a bar is as long as its longest side whatever way it was authored.
/// <see cref="WallMetres"/> is a tube's, a shell's or a box's wall; zero means "work it out from the declared mass
/// and the material's density", as a hollow thing whose wall nobody measured.
/// </summary>
public readonly record struct ItemShape(ItemShapeKind Kind, Vector3 Size, float WallMetres = 0f)
{
    /// <summary>A shape that was actually declared, with three positive extents.</summary>
    public bool IsDeclared => Kind != ItemShapeKind.Unspecified
                              && Size.X > 0f && Size.Y > 0f && Size.Z > 0f;

    /// <summary>The half-width of the part of the shape that meets a floor: the smallest outer dimension's
    /// half, because a face meets its ground on its edges, not over its whole area.</summary>
    public float ContactRadiusMetres
        => Math.Clamp(0.5f * MathF.Min(Size.X, MathF.Min(Size.Y, Size.Z)), 0.0005f, 0.5f);

    /// <summary>Today's fallback, the cube of the item's mass at its material's density.</summary>
    public static ItemShape Cube(float side) => new(ItemShapeKind.Block, new Vector3(side));
}

/// <summary>
/// How a free item of a declared shape resonates (docs/PHYSICS_BOUNDARY.md 18.12-18.13): its first dozen modes,
/// each at the frequency its own law gives, with its own T60, its own radiated level and its own share of the
/// impact's energy. Every frequency, level and length is a closed form from the shape, the materials, the Hertz
/// contact and the material's losses; no note is a table entry by item name. The resonance is not a bell's chord:
/// a slender bar in bending is a line dipole and its lowest mode is far below its kHz modes in level, the blow's
/// half-sine spectrum colours which modes it excites, and the surface it lands on takes the vibration away.
/// </summary>
public static class ItemModes
{
    /// <summary>The most modes carried to the synth: a dozen is a coloured impact, and the render's cost is
    /// bounded by it.</summary>
    public const int MaxModes = 12;

    /// <summary>Above this a mode is left out: what the ear calls the resonance is below it, and a synth
    /// partial near the sampler's ceiling only folds back.</summary>
    public const float MaxHz = 12000f;

    private static readonly float AirDensity = Air.Reference.Density;
    private static readonly float AirSpeed = AcousticConstants.SpeedOfSound;

    /// <summary>One mode: its note, seconds to fall 60 dB, its level relative to the strongest mode, its total
    /// loss factor and the share of the impact's energy it radiates over its decay.</summary>
    public readonly record struct Mode(float Hz, float Seconds, float Gain, float Loss, float RadiatedShare,
                                       float RadiationLoss = 0f);

    /// <summary>One geometric mode before the materials, contact and impact decide its level and length.</summary>
    private readonly record struct Geometry(float Hz, float Sigma, float Area, float ModalMass, float Shape);

    /// <summary>An item's free resonance in nothing: no support takes it and no contact colours it, for the
    /// material and shape laws alone.</summary>
    public static List<Mode> Free(MaterialProperties material, ItemShape shape, float massKg, int seed = 0)
        => Free(material, shape, massKg, default, 0f, massKg, seed);

    /// <summary>
    /// A free item's modes, lowest first, or empty when it declares no shape or its first mode is above
    /// hearing. <paramref name="support"/> is what it lands on; <paramref name="contactSeconds"/> the Hertz
    /// contact's length; <paramref name="reducedMassKg"/> the pair's reduced mass; <paramref name="seed"/>
    /// gives the contact point and the section's irregularity, so two landings are not identical.
    /// </summary>
    public static List<Mode> Free(MaterialProperties material, ItemShape shape, float massKg,
                                  MaterialProperties support, float contactSeconds, float reducedMassKg, int seed = 0)
        => Modes(material, shape, massKg, support, null, contactSeconds, reducedMassKg, seed, out _);

    /// <summary>
    /// A dropped thing's modes once it has landed and lies on <paramref name="floor"/>, a plate
    /// <paramref name="floorThicknessMetres"/> thick, pressed on it by <paramref name="weightNewtons"/>
    /// (docs/PHYSICS_BOUNDARY.md 18.21): the floor takes each mode through the few points it rests on
    /// (<see cref="RestingLoss"/>), not through the whole mode as a joint does. <paramref name="strongestGain"/> is
    /// the strongest mode's level before the levels are made relative, in <see cref="FloorGain"/>'s units, so the
    /// floor's own ring can be set against it.
    /// </summary>
    public static List<Mode> Landed(MaterialProperties material, ItemShape shape, float massKg,
                                    MaterialProperties floor, float floorThicknessMetres, float weightNewtons,
                                    float contactSeconds, float reducedMassKg, int seed, out float strongestGain)
        => Modes(material, shape, massKg, floor, new Resting(floorThicknessMetres, weightNewtons, shape.ContactRadiusMetres),
                 contactSeconds, reducedMassKg, seed, out strongestGain);

    /// <summary>What a landed thing rests on beyond the floor's material: the floor's thickness, the weight on it
    /// and the radius of the points that carry it.</summary>
    private readonly record struct Resting(float FloorThicknessMetres, float WeightNewtons, float ContactRadiusMetres);

    private static List<Mode> Modes(MaterialProperties material, ItemShape shape, float massKg,
                                    MaterialProperties support, Resting? resting, float contactSeconds,
                                    float reducedMassKg, int seed, out float strongestGain)
    {
        strongestGain = 0f;
        var geometry = new List<Geometry>(MaxModes);
        float rho = MathF.Max(1f, material.DensityKgM3);
        float e = material.YoungsModulusGPa * 1e9f;
        if (e <= 0f || !shape.IsDeclared) return new List<Mode>();

        var rng = new Random(seed);
        // A landed bar meets the floor near an end, a plate near a corner: its mode shapes there decide which
        // modes the blow excites, and they are not all alike (a centre blow misses the odd modes).
        float contactX = 0.04f + 0.12f * (float)rng.NextDouble();
        float contactY = 0.04f + 0.12f * (float)rng.NextDouble();

        Shapes(geometry, material, shape, massKg, rho, e, contactX, contactY);

        var modes = new List<Mode>(geometry.Count);
        float strongest = 0f;
        foreach (var mode in geometry)
        {
            // A real section is not the ideal one: a small irregularity detunes a mode by a few parts in a
            // thousand and changes how strongly the contact meets it (Rayleigh, The Theory of Sound, I, sec. 68).
            float hz = mode.Hz * (1f + 0.004f * (float)(rng.NextDouble() * 2.0 - 1.0));
            if (!(hz > 0f) || hz < PanelAcoustics.MinimumRingHz || hz > MaxHz) continue;

            float supportLoss = resting is { } r
                ? RestingLoss(material, support, r.FloorThicknessMetres, r.WeightNewtons, r.ContactRadiusMetres,
                              mode.ModalMass, mode.Shape, hz)
                : SupportLoss(material, support, hz);
            float loss = MathF.Max(1e-5f, material.LossAt(hz) + supportLoss);
            float omega = MathF.Tau * hz;
            float farField = AirDensity * AirSpeed * MathF.Max(0f, mode.Sigma) * MathF.Max(0f, mode.Area)
                             / (omega * MathF.Max(1e-4f, mode.ModalMass));
            float total = loss + farField;
            float seconds = PanelAcoustics.RingSeconds(total, hz);

            // The blow's spectrum at this mode and the shape's motion where it landed set how much of the
            // impact's energy this mode gets (Impulse 1: F(f)/J is the half-sine's normalised spectrum).
            float force = ForceSpectrum(hz, contactSeconds);
            float vibration = force * force * mode.Shape * mode.Shape
                              * MathF.Max(0f, reducedMassKg) / MathF.Max(1e-4f, mode.ModalMass);
            float radiated = vibration * farField / total;

            float gain = force * MathF.Abs(mode.Shape) * omega
                         * MathF.Sqrt(MathF.Max(1e-8f, mode.Sigma) * MathF.Max(1e-8f, mode.Area))
                         / MathF.Max(1e-4f, mode.ModalMass)
                         * (1f + 0.08f * (float)(rng.NextDouble() * 2.0 - 1.0));
            strongest = MathF.Max(strongest, gain);
            modes.Add(new Mode(hz, seconds, gain, total, MathF.Max(0f, radiated), farField));
        }

        // Levels are relative; the impact's is applied once to the whole resonance (ImpactAcoustics.Dropped).
        strongestGain = strongest;
        if (strongest > 1e-12f)
            for (int i = 0; i < modes.Count; i++) modes[i] = modes[i] with { Gain = modes[i].Gain / strongest };
        return modes;
    }

    /// <summary>The shape's geometric modes with the blow at (<paramref name="contactX"/>, <paramref name="contactY"/>),
    /// fractions of its long and middle sides.</summary>
    private static void Shapes(List<Geometry> geometry, MaterialProperties material, ItemShape shape, float massKg,
                               float rho, float e, float contactX, float contactY)
    {
        var (longSide, middle, shortSide) = Extents(shape.Size);
        switch (shape.Kind)
        {
            case ItemShapeKind.Bar:
                Beam(geometry, longSide, middle, shortSide, massKg, rho, e, contactX);
                break;

            case ItemShapeKind.Block:
                Block(geometry, longSide, middle, shortSide, massKg, rho, e, contactX);
                break;

            case ItemShapeKind.Tube:
                Tube(geometry, longSide, middle, shape.WallMetres, massKg, rho, e, contactX);
                break;

            case ItemShapeKind.Plate:
                Plate(geometry, longSide, middle, shortSide, rho, e, contactX, contactY);
                break;

            case ItemShapeKind.Shell:
                Shell(geometry, material, longSide, middle, shape.WallMetres, massKg, rho, e);
                break;

            case ItemShapeKind.Box:
                Box(geometry, longSide, middle, shortSide, shape.WallMetres, massKg, rho, e, contactX, contactY);
                break;
        }
    }

    /// <summary>
    /// One mode as a body to be driven (docs/CONTACT_IN_TIME.md stage 1): its note, its modal mass, its loss factor
    /// in the material alone and the part of that which is radiation, the area it radiates from times its radiation
    /// efficiency, and its shape at each of the points it may be touched, normalised to a mean square of one over the
    /// surface so a modal velocity is the surface's RMS velocity.
    /// </summary>
    public readonly record struct BodyMode(float Hz, float ModalMass, float Loss, float RadiationLoss,
                                           float RadiatingArea, float[] Shape);

    /// <summary>
    /// The same laws as <see cref="Free(MaterialProperties, ItemShape, float, MaterialProperties, float, float, int)"/>
    /// without the blow: what a contact solved in time drives, its force decided sample by sample rather than as a
    /// half-sine. <paramref name="at"/> holds the touch points as fractions of the long and middle sides; nothing
    /// takes the vibration but the material and the air, because the contact itself is what couples it to a floor.
    /// </summary>
    public static List<BodyMode> Body(MaterialProperties material, ItemShape shape, float massKg,
                                      ReadOnlySpan<Vector2> at, int seed = 0)
    {
        var result = new List<BodyMode>();
        float rho = MathF.Max(1f, material.DensityKgM3);
        float e = material.YoungsModulusGPa * 1e9f;
        if (e <= 0f || !shape.IsDeclared || at.Length == 0) return result;

        var perPoint = new List<Geometry>[at.Length];
        for (int p = 0; p < at.Length; p++)
        {
            perPoint[p] = new List<Geometry>(MaxModes);
            Shapes(perPoint[p], material, shape, massKg, rho, e, at[p].X, at[p].Y);
        }

        var rng = new Random(seed);
        for (int m = 0; m < perPoint[0].Count; m++)
        {
            var mode = perPoint[0][m];
            float hz = mode.Hz * (1f + 0.004f * (float)(rng.NextDouble() * 2.0 - 1.0));
            if (!(hz > 0f) || hz < PanelAcoustics.MinimumRingHz || hz > MaxHz) continue;
            float omega = MathF.Tau * hz;
            float radiating = MathF.Max(0f, mode.Sigma) * MathF.Max(0f, mode.Area);
            float farField = AirDensity * AirSpeed * radiating / (omega * MathF.Max(1e-4f, mode.ModalMass));
            var shapes = new float[at.Length];
            for (int p = 0; p < at.Length; p++) shapes[p] = perPoint[p][m].Shape;
            result.Add(new BodyMode(hz, MathF.Max(1e-4f, mode.ModalMass),
                                    MathF.Max(1e-5f, material.LossAt(hz)) + farField, farField, radiating, shapes));
        }
        return result;
    }

    /// <summary>
    /// A body's modes (<see cref="Body"/>) once the thing lies on <paramref name="floor"/>, a plate
    /// <paramref name="floorThicknessMetres"/> thick, pressed on it by <paramref name="weightNewtons"/>: each mode's loss
    /// gains what the few points it rests on take (<see cref="RestingLoss"/>), the same law a dropped thing follows
    /// (<see cref="Landed"/>), for a contact solved in time or a spectrum of a lasting one. Its shape at the contact is
    /// the root mean square of the mode's shape over the touch points the body was built with.
    /// </summary>
    public static List<BodyMode> Rested(List<BodyMode> modes, MaterialProperties material, MaterialProperties floor,
                                        float floorThicknessMetres, float weightNewtons, float contactRadiusMetres)
    {
        for (int k = 0; k < modes.Count; k++)
        {
            var mode = modes[k];
            float sum = 0f;
            foreach (float shape in mode.Shape) sum += shape * shape;
            float atContact = mode.Shape.Length > 0 ? MathF.Sqrt(sum / mode.Shape.Length) : 1f;
            modes[k] = mode with
            {
                Loss = mode.Loss + RestingLoss(material, floor, floorThicknessMetres, weightNewtons, contactRadiusMetres,
                                               mode.ModalMass, atContact, mode.Hz)
            };
        }
        return modes;
    }

    /// <summary>The three sides, longest first; a zero or negative side is no shape at all.</summary>
    private static (float Long, float Middle, float Short) Extents(Vector3 size)
    {
        float a = MathF.Abs(size.X), b = MathF.Abs(size.Y), c = MathF.Abs(size.Z);
        float longSide = MathF.Max(a, MathF.Max(b, c));
        float shortSide = MathF.Min(a, MathF.Min(b, c));
        float middle = a + b + c - longSide - shortSide;
        return (longSide, middle, shortSide);
    }

    // ── Bars, blocks and a tube's whole-body bending ───────────────────────────────────────────────

    /// <summary>
    /// Free-free Euler-Bernoulli bending, f_n = (beta_n L)^2 / (2 pi L^2) sqrt(E I / (rho A)) = (beta_n L)^2 /
    /// (2 pi L^2) r sqrt(E / rho) with r the section's radius of gyration. The roots beta_n L are 4.7300,
    /// 7.8532, 10.9956, 14.1372, 17.2788; past these (2n + 3) pi / 2 (Rayleigh, The Theory of Sound, Vol. I,
    /// 2nd ed., section 170; Blevins, Formulas for Natural Frequency and Mode Shape, 1979, Table 8-1). The
    /// thinnest direction bends first.
    /// </summary>
    private static void Beam(List<Geometry> modes, float length, float width, float thickness,
                             float massKg, float rho, float e, float contact)
    {
        if (length <= 0f || thickness <= 0f || width <= 0f) return;
        float radius = thickness / MathF.Sqrt(12f);
        // The two front and back faces of the section are the dipole; they are a thickness apart.
        BeamModes(modes, length, radius, thickness * 0.5f, 2f * length * width, 1f, massKg, rho, e, contact);
    }

    /// <summary>
    /// A compact block takes the same free-free bending law from its own longest side, its first modes; it is
    /// the fallback shape and has no closed-form first mode. A compact body radiates as a monopole whose
    /// efficiency is (k a)^2 / (1 + (k a)^2), a its size (Fahy, Sound and Structural Vibration, 2nd ed.,
    /// section 4.5; Morse and Ingard, Theoretical Acoustics, 1968, chapter 7).
    /// </summary>
    private static void Block(List<Geometry> modes, float length, float width, float thickness,
                              float massKg, float rho, float e, float contact)
    {
        if (length <= 0f || width <= 0f || thickness <= 0f) return;
        float radius = thickness / MathF.Sqrt(12f);
        float volume = length * width * thickness;
        float size = MathF.Cbrt(volume);
        float surface = 2f * (length * width + length * thickness + width * thickness);
        float modalMass = massKg;
        for (int n = 0; n < MaxModes; n++)
        {
            double root = FreeRoot(n);
            double hz = root * root / (2 * Math.PI * length * length) * radius * MathF.Sqrt(e / rho);
            if (hz > MaxHz) break;
            float sigma = Compact((float)hz, size);
            modes.Add(new Geometry((float)hz, sigma, surface, modalMass, NormalisedBeam(n, contact)));
        }
    }

    /// <summary>The free-free beam roots beta_n L (Rayleigh I section 170; Blevins 1979 table 8-1).</summary>
    private static readonly double[] FreeRoots = { 4.73004074, 7.85320462, 10.9956078, 14.1371655, 17.2787597 };

    private static double FreeRoot(int n) => n < FreeRoots.Length ? FreeRoots[n] : (2 * n + 3) * Math.PI / 2;

    /// <summary>The free-free beam's mode n at x/L (Rayleigh I section 170; Blevins 1979 table 8-1).</summary>
    private static double FreeBeam(int n, double xOverL)
    {
        double b = FreeRoot(n), x = b * Math.Clamp(xOverL, 0, 1);
        double s = (Math.Cosh(b) - Math.Cos(b)) / (Math.Sinh(b) - Math.Sin(b));
        return Math.Cosh(x) + Math.Cos(x) - s * (Math.Sinh(x) + Math.Sin(x));
    }

    /// <summary>The beam's mode n at x/L normalised to a mean square of one, so the modal mass is the whole
    /// mass and a mode's share of an impulse's energy is its shape there squared.</summary>
    private static float NormalisedBeam(int n, float xOverL)
    {
        const int steps = 128;
        double sum = 0, dx = 1.0 / steps;
        for (int i = 0; i <= steps; i++)
        {
            double s = FreeBeam(n, i * dx);
            double w = i == 0 || i == steps ? 1 : i % 2 == 0 ? 2 : 4;
            sum += w * s * s;
        }
        double rms = Math.Sqrt(sum * dx / 3);
        return (float)(FreeBeam(n, xOverL) / Math.Max(1e-9, rms));
    }

    private static void BeamModes(List<Geometry> modes, float length, float radius, float dipoleHalf,
                                  float area, float meanSquare, float modalMass, float rho, float e, float contact)
    {
        for (int n = 0; n < MaxModes; n++)
        {
            double root = FreeRoot(n);
            double hz = root * root / (2 * Math.PI * length * length) * radius * MathF.Sqrt(e / rho);
            if (hz > MaxHz) break;
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            float sigma = Dipole((float)hz, dipoleHalf);
            modes.Add(new Geometry((float)hz, sigma, area * meanSquare, modalMass, NormalisedBeam(n, contact)));
        }
    }

    /// <summary>
    /// A tube's whole body bends as the same free-free beam, with I = pi (Ro^4 - Ri^4) / 4 and A = pi (Ro^2 -
    /// Ri^2); its wall rings in its circumferential modes n = 2, ... (Love; Rayleigh II section 233). A wall
    /// nobody declared is the one the declared mass makes at the material's density. A cylinder moving
    /// sideways is a line dipole (Fahy section 4.5); a ring mode is a multipole of order n, nearly silent
    /// until its circumference is n wavelengths round (Junger and Feit, Sound, Structures and Their
    /// Interaction, 2nd ed., chapter 7).
    /// </summary>
    private static void Tube(List<Geometry> modes, float length, float diameter, float wall,
                             float massKg, float rho, float e, float contact)
    {
        if (length <= 0f || diameter <= 0f) return;
        float ro = diameter / 2f;
        float ri = InnerRadius(ro, wall, massKg, rho, length);
        float area = MathF.PI * (ro * ro - ri * ri);
        if (area <= 0f) return;
        float inertia = MathF.PI * (MathF.Pow(ro, 4) - MathF.Pow(ri, 4)) / 4f;
        float radius = MathF.Sqrt(inertia / area);
        // A cylinder's transverse motion radiates as a line dipole: its surface moves as cos(theta) round it,
        // a mean square of a half, from the whole lateral surface.
        BeamModes(modes, length, radius, ro, MathF.PI * diameter * length, 0.5f, massKg, rho, e, contact);

        float h = MathF.Max(1e-4f, ro - ri);
        for (int n = 2; n <= 12; n++)
        {
            double hz = Ring((ro + ri) / 2f, h, rho, e, 0.3, n);
            if (hz > MaxHz) break;
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            float kr = MathF.Tau * (float)hz / AirSpeed * ro;
            float sigma = 1f / (1f + MathF.Pow(n / MathF.Max(1e-6f, kr), 2f * n));
            // The ring's radial and tangential motion together: kinetic energy (1 + 1/n^2) of the radial's.
            float modal = rho * h * length * MathF.PI * (ro + ri) / 2f * (1f + 1f / (n * n));
            modes.Add(new Geometry((float)hz, sigma, MathF.PI * diameter * length * 0.5f, modal, 1f));
        }
    }

    /// <summary>Love's inextensional ring mode n: f = (1 / (2 pi a^2)) sqrt(D / (rho h)) n (n^2 - 1) /
    /// sqrt(n^2 + 1), D = E h^3 / (12 (1 - nu^2)) (Love, A Treatise on the Mathematical Theory of Elasticity,
    /// 4th ed., section 285; Rayleigh, The Theory of Sound, Vol. II, section 233).</summary>
    private static double Ring(double radius, double wall, double rho, double e, double nu, int n)
    {
        double rigidity = e * Math.Pow(wall, 3) / (12 * (1 - nu * nu));
        double scale = Math.Sqrt(rigidity / (rho * wall)) / (Math.Tau * radius * radius);
        return scale * n * (n * n - 1) / Math.Sqrt(n * n + 1);
    }

    // ── Plates and shells ───────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The plate law <see cref="PanelAcoustics.RingHz"/> already uses: simply supported, f = 0.4755 t sqrt(E /
    /// rho) (m^2 / a^2 + n^2 / b^2) (Leissa, Vibration of Plates, NASA SP-160, 1969, chapter 4). A point blow
    /// excites every m and n, so the first several are taken in order; a free plate below coincidence
    /// radiates from its edges only (Maidanik, J. Acoust. Soc. Am. 34 (1962) 809) and its two faces cancel
    /// towards a dipole until the edges are a wavelength apart (Fahy section 4.5).
    /// </summary>
    private static void Plate(List<Geometry> modes, float width, float height, float thickness,
                              float rho, float e, float contactU, float contactV)
    {
        if (width <= 0f || height <= 0f || thickness <= 0f) return;
        float a = MathF.Max(0.02f, width), b = MathF.Max(0.02f, height);
        float t = Math.Clamp(thickness, 0.0002f, 0.5f);
        float scale = 0.4755f * t * MathF.Sqrt(e / rho);
        float fc = WallTransmission.CriticalHz(e, rho, t);
        float modal = rho * t * a * b / 4f;
        float area = 2f * a * b;
        var found = new List<(float Hz, int M, int N, float Shape)>();

        for (int m = 1; m <= 20; m++)
            for (int n = 1; n <= 20; n++)
            {
                float hz = scale * (m * m / (a * a) + n * n / (b * b));
                if (hz < PanelAcoustics.MinimumRingHz) continue;
                if (hz > MaxHz) break;
                // Mean square one: sin^2 averages a half each way.
                float shape = 2f * MathF.Sin(m * MathF.PI * contactU) * MathF.Sin(n * MathF.PI * contactV);
                found.Add((hz, m, n, shape));
            }

        found.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        foreach (var (hz, _, _, shape) in found)
        {
            if (modes.Count >= MaxModes) break;
            float sigma = PlateSigma(hz, fc, a, b) * Dipole(hz, MathF.Min(a, b) * 0.5f);
            modes.Add(new Geometry(hz, sigma, area, modal, shape));
        }
    }

    /// <summary>
    /// A thin cylindrical shell: the breathing mode f = c_p / (2 pi a), c_p = sqrt(E / (rho (1 - nu^2))), and the
    /// inextensional bending modes from <see cref="Ring"/> (Rayleigh II section 233; Love section 285). The
    /// breathing mode radiates as a compact source, (k a)^2 / (1 + (k a)^2); the n-th bending mode as a
    /// multipole of order n (Junger and Feit chapter 7).
    /// </summary>
    private static void Shell(List<Geometry> modes, MaterialProperties material, float length, float diameter,
                              float wall, float massKg, float rho, float e)
    {
        if (length <= 0f || diameter <= 0f) return;
        float a = diameter / 2f;
        float h = Wall(a, wall, massKg, rho, length);
        float nu = material.Poisson;
        float plateSpeed = MathF.Sqrt(e / (rho * (1f - nu * nu)));
        float area = MathF.PI * diameter * length;
        float breathing = plateSpeed / (MathF.Tau * a);
        if (breathing >= PanelAcoustics.MinimumRingHz && breathing <= MaxHz)
            modes.Add(new Geometry(breathing, Compact(breathing, a), area, massKg, 1f));

        for (int n = 2; n <= 12; n++)
        {
            double hz = Ring(a, h, rho, e, nu, n);
            if (hz > MaxHz) break;
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            float kr = MathF.Tau * (float)hz / AirSpeed * a;
            float sigma = 1f / (1f + MathF.Pow(n / MathF.Max(1e-6f, kr), 2f * n));
            float modal = rho * h * length * MathF.PI * a * (1f + 1f / (n * n));
            modes.Add(new Geometry((float)hz, sigma, area * 0.5f, modal, 1f));
        }
    }

    /// <summary>
    /// A hollow box of thin walls lands on its largest face, and every face rings as a plate on the box's edges:
    /// simply supported, the same Leissa law as <see cref="Plate"/> (Leissa, Vibration of Plates, NASA SP-160,
    /// 1969, chapter 4), its wall declared or the one the declared mass makes over the six faces. The air shut in
    /// joins them: a face mode that changes the box's volume (odd m and n) sweeps s = 8ab / (m n pi^2) of it, and the
    /// air pushes back on every such mode of every face by rho0 c^2 s_i s_j / V (Pretlove, J. Sound Vib. 2 (1965)
    /// 197; Dowell and Voss, AIAA J. 1 (1963) 476, for several flexible walls on one cavity). That stiffness is solved
    /// with the faces' own, diag(omega^2) + K s s^T in mass-normalised coordinates, by Jacobi's rotations (Jacobi,
    /// Crelle 30 (1846) 51; Golub and Van Loan, Matrix Computations, 4th ed., 8.5), so a face is heard through the
    /// air in the others: the struck face's breathing mode is shared out, and a face opposite rings with it. Each
    /// shape is 2 sin sin, a mean square of one, a face's modal mass its whole mass; a coupled mode's modal mass is
    /// one, its shape the struck face's part at the blow, and it radiates from every face it moves by Maidanik's
    /// efficiency on that face. The inside is closed, so nothing cancels round an edge.
    /// </summary>
    private static void Box(List<Geometry> modes, float length, float width, float depth, float wall,
                            float massKg, float rho, float e, float contactU, float contactV)
    {
        if (length <= 0f || width <= 0f || depth <= 0f) return;
        float t = BoxWall(length, width, depth, wall, massKg, rho);
        float scale = 0.4755f * t * MathF.Sqrt(e / rho);
        float fc = WallTransmission.CriticalHz(e, rho, t);
        float volume = length * width * depth;
        double airStiffness = AirDensity * AirSpeed * AirSpeed / volume;

        // The faces: the struck one (index 0), the one opposite, then the two of each other pair.
        var faces = new (float A, float B)[]
        {
            (length, width), (length, width), (length, depth), (length, depth), (width, depth), (width, depth),
        };
        var plain = new List<(float Hz, float Shape)>();
        var coupled = new List<(double Hz, int Face, double Swept, double Mass, float Shape)>();
        for (int face = 0; face < faces.Length; face++)
        {
            var (a, b) = faces[face];
            double mass = rho * t * a * b;
            for (int m = 1; m <= 20; m++)
                for (int n = 1; n <= 20; n++)
                {
                    float hz = scale * (m * m / (a * a) + n * n / (b * b));
                    if (hz > MaxHz) break;
                    float shape = face == 0 ? 2f * MathF.Sin(m * MathF.PI * contactU) * MathF.Sin(n * MathF.PI * contactV) : 0f;
                    // A mode that does not change the volume meets no air and no other face.
                    if (m % 2 == 1 && n % 2 == 1)
                        coupled.Add((hz, face, 8.0 * a * b / (m * n * Math.PI * Math.PI), mass, shape));
                    else if (face == 0 && hz >= PanelAcoustics.MinimumRingHz)
                        plain.Add((hz, shape));
                }
        }
        // The lowest of them: the air couples by volume, and a face mode far above another's barely moves it.
        coupled.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        if (coupled.Count > CoupledFaceModes) coupled.RemoveRange(CoupledFaceModes, coupled.Count - CoupledFaceModes);

        int count = coupled.Count;
        var matrix = new double[count, count];
        var normalised = new double[count];
        for (int i = 0; i < count; i++) normalised[i] = coupled[i].Swept / Math.Sqrt(coupled[i].Mass);
        for (int i = 0; i < count; i++)
        {
            double omega = 2 * Math.PI * coupled[i].Hz;
            for (int j = 0; j < count; j++) matrix[i, j] = airStiffness * normalised[i] * normalised[j];
            matrix[i, i] += omega * omega;
        }
        var vectors = JacobiEigen(matrix, out var values);

        var found = new List<(float Hz, float Shape, float Radiating)>();
        foreach (var (hz, shape) in plain)
        {
            var (a, b) = faces[0];
            float modal = rho * t * a * b;
            // The coupled modes carry a modal mass of one; a plain face mode is put the same way.
            found.Add((hz, shape / MathF.Sqrt(modal), PlateSigma(hz, fc, a, b) * a * b / modal));
        }
        for (int r = 0; r < count; r++)
        {
            float hz = (float)(Math.Sqrt(Math.Max(0, values[r])) / (2 * Math.PI));
            if (hz < PanelAcoustics.MinimumRingHz || hz > MaxHz) continue;
            double struck = 0, shape = 0, radiating = 0;
            for (int i = 0; i < count; i++)
            {
                double v = vectors[i, r];
                var (a, b) = faces[coupled[i].Face];
                radiating += PlateSigma(hz, fc, a, b) * a * b * v * v / coupled[i].Mass;
                if (coupled[i].Face != 0) continue;
                struck += v * v;
                shape += v * coupled[i].Shape / Math.Sqrt(coupled[i].Mass);
            }
            // A mode that hardly moves the struck face is not reached by the blow on it.
            if (struck < MinStruckShare) continue;
            found.Add((hz, (float)shape, (float)radiating));
        }

        found.Sort((x, y) => x.Hz.CompareTo(y.Hz));
        foreach (var (hz, shape, radiating) in found)
        {
            if (modes.Count >= MaxModes) break;
            modes.Add(new Geometry(hz, 1f, radiating, 1f, shape));
        }
    }

    /// <summary>How many of the faces' volume-changing modes the shut-in air is solved over: the lowest, which hold
    /// the twelve heard; past this they are far above the struck face's first modes.</summary>
    private const int CoupledFaceModes = 36;

    /// <summary>A coupled mode with less than this share of its motion in the struck face is not reached by the blow.</summary>
    private const double MinStruckShare = 0.01;

    /// <summary>
    /// A real symmetric matrix's eigenvalues and eigenvectors (the columns of the result) by Jacobi's cyclic
    /// rotations (Golub and Van Loan, Matrix Computations, 4th ed., 8.5.2): each rotation zeroes one off-diagonal
    /// pair, and the sweeps go on until what is left off the diagonal is negligible. Robust where two faces are
    /// alike and their notes equal, which a tridiagonal shortcut handles less gracefully.
    /// </summary>
    private static double[,] JacobiEigen(double[,] a, out double[] values)
    {
        int n = a.GetLength(0);
        var v = new double[n, n];
        for (int i = 0; i < n; i++) v[i, i] = 1;
        double scale = 0;
        for (int i = 0; i < n; i++) scale += a[i, i] * a[i, i];
        for (int sweep = 0; sweep < 50; sweep++)
        {
            double off = 0;
            for (int p = 0; p < n; p++) for (int q = p + 1; q < n; q++) off += a[p, q] * a[p, q];
            if (off <= 1e-24 * scale) break;
            for (int p = 0; p < n; p++)
                for (int q = p + 1; q < n; q++)
                {
                    if (a[p, q] == 0) continue;
                    double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                    double tan = Math.Sign(theta == 0 ? 1 : theta) / (Math.Abs(theta) + Math.Sqrt(theta * theta + 1));
                    double c = 1 / Math.Sqrt(tan * tan + 1), s = tan * c;
                    for (int k = 0; k < n; k++)
                    {
                        double akp = a[k, p], akq = a[k, q];
                        a[k, p] = c * akp - s * akq;
                        a[k, q] = s * akp + c * akq;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double apk = a[p, k], aqk = a[q, k];
                        a[p, k] = c * apk - s * aqk;
                        a[q, k] = s * apk + c * aqk;
                    }
                    for (int k = 0; k < n; k++)
                    {
                        double vkp = v[k, p], vkq = v[k, q];
                        v[k, p] = c * vkp - s * vkq;
                        v[k, q] = s * vkp + c * vkq;
                    }
                }
        }
        values = new double[n];
        for (int i = 0; i < n; i++) values[i] = a[i, i];
        return v;
    }

    /// <summary>A hollow shape's inner radius: its declared wall, else the wall the declared mass makes on
    /// its lateral surface at the material's density. Clamped to a thin section so the laws stay thin.</summary>
    private static float InnerRadius(float outer, float wall, float massKg, float rho, float length)
    {
        if (wall <= 0f)
        {
            float area = MathF.Max(1e-8f, massKg / (rho * MathF.Max(1e-4f, length)));
            float innerArea = MathF.Max(0f, MathF.PI * outer * outer - area);
            return MathF.Sqrt(innerArea / MathF.PI);
        }
        return MathF.Max(0f, outer - Math.Clamp(wall, 0.0002f, outer / 2f));
    }

    /// <summary>A box's wall: declared, else the one the declared mass makes over its six faces at the material's
    /// density.</summary>
    private static float BoxWall(float length, float width, float depth, float wall, float massKg, float rho)
    {
        float surface = 2f * (length * width + length * depth + width * depth);
        float t = wall > 0f ? wall : massKg / (rho * surface);
        return Math.Clamp(t, 0.0002f, depth / 2f);
    }

    /// <summary>The wall of a hollow shape, metres, by the same rules its modes use: a tube's, a shell's or a box's,
    /// declared or made by its mass. Zero for a solid.</summary>
    public static float WallOf(MaterialProperties material, ItemShape shape, float massKg)
    {
        if (!shape.IsDeclared) return 0f;
        float rho = MathF.Max(1f, material.DensityKgM3);
        var (longSide, middle, shortSide) = Extents(shape.Size);
        return shape.Kind switch
        {
            ItemShapeKind.Tube => middle / 2f - InnerRadius(middle / 2f, shape.WallMetres, massKg, rho, longSide),
            ItemShapeKind.Shell => Wall(middle / 2f, shape.WallMetres, massKg, rho, longSide),
            ItemShapeKind.Box => BoxWall(longSide, middle, shortSide, shape.WallMetres, massKg, rho),
            _ => 0f,
        };
    }

    /// <summary>A shell's wall: declared, else the one the declared mass makes over its lateral surface,
    /// pi D L, at the material's density.</summary>
    private static float Wall(float radius, float wall, float massKg, float rho, float length)
    {
        if (wall > 0f) return Math.Clamp(wall, 0.0002f, radius / 2f);
        float area = MathF.Max(1e-8f, MathF.PI * 2f * radius * MathF.Max(1e-4f, length));
        return Math.Clamp(massKg / (rho * area), 0.0002f, radius / 2f);
    }

    // ── Radiation, excitation and the surface it lands on ──────────────────────────────────────────

    /// <summary>
    /// A compact dipole's radiation efficiency, (k a)^2 / (1 + (k a)^2), a the half-separation of the two
    /// faces that move opposite ways: a slender bar's faces, a tube's front and back, a free plate's two
    /// sides. It is nearly silent where ka is much below one (Fahy, Sound and Structural Vibration, 2nd ed.,
    /// section 4.5; Morse and Ingard, Theoretical Acoustics, 1968, chapter 7).
    /// </summary>
    public static float Dipole(float hz, float a)
    {
        float x = MathF.Tau * hz / AirSpeed * MathF.Max(1e-4f, a);
        return x * x / (1f + x * x);
    }

    /// <summary>A compact body's radiation: (k a)^2 / (1 + (k a)^2) (Fahy section 4.5).</summary>
    private static float Compact(float hz, float a) => Dipole(hz, a);

    /// <summary>
    /// A simply supported plate's radiation efficiency: Maidanik's edge and corner radiation below
    /// coincidence, about one above it (Maidanik, J. Acoust. Soc. Am. 34 (1962) 809; Leppington, Broadbent
    /// and Heron, J. Sound Vib. 61 (1978) 1).
    /// </summary>
    public static float PlateSigma(float f, float fc, float a, float b)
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

    /// <summary>
    /// The normalised spectrum of a half-sine blow of length tau, |cos(pi f tau) / (1 - (2 f tau)^2)|: it is
    /// one at zero and falls as 1/f^2 above 1/tau, its nulls at f = 3/(2 tau), 5/(2 tau), ... (Harris and
    /// Crede, Shock and Vibration Handbook, 3rd ed., chapter 8; Thomson, Theory of Vibration with Applications).
    /// </summary>
    public static float ForceSpectrum(float hz, float contactSeconds)
    {
        if (!(contactSeconds > 0f)) return 1f;
        float x = hz * contactSeconds;
        float denominator = 1f - 4f * x * x;
        if (MathF.Abs(denominator) < 1e-3f) return MathF.PI / 4f;
        return MathF.Abs(MathF.Cos(MathF.PI * x) / denominator);
    }

    /// <summary>
    /// What the floor takes from a resting thing, as a loss factor: the contact puts the two materials in
    /// series, so the surface's own loss counts by the share of the joint's strain energy its compliance
    /// holds (the modal strain energy method, Ungar and Kerwin, J. Acoust. Soc. Am. 34 (1962) 954; support
    /// loss, Hao, Erbil and Ayazi, J. Microelectromech. Syst. 12 (2003) 328). Carpet takes most, concrete
    /// less, metal least, in the struck material's own numbers.
    /// </summary>
    public static float SupportLoss(MaterialProperties material, MaterialProperties support, float hz)
    {
        float item = MathF.Max(1e-4f, material.AcrossGrainGPa);
        float floor = MathF.Max(1e-4f, support.AcrossGrainGPa);
        float share = (1f / floor) / (1f / item + 1f / floor);
        return MathF.Max(0f, support.LossAt(hz)) * share;
    }

    /// <summary>A body set down on a plane is held by three points: three fix a rigid body on a plane, and a
    /// bar, a box or a bottle on a hard floor is never flat to within the few micrometres a fourth would need.</summary>
    public const int RestingPoints = 3;

    /// <summary>
    /// What a hard floor takes from a thing lying on it, as a loss factor: the joint is the few points it rests on
    /// (<see cref="RestingPoints"/>), not the whole mode. Each point is a Hertz contact under its share of the
    /// weight, stiffness k = (6 P R E*^2)^(1/3) (Johnson, Contact Mechanics, 1985, section 4.2). The springs stiffen
    /// the mode by n phi^2 k against its own omega^2 M (Rayleigh's principle, The Theory of Sound, Vol. I, section
    /// 88), and that share of its strain energy is lost at the contact's own loss factor (the modal strain energy
    /// method, Ungar and Kerwin, J. Acoust. Soc. Am. 34 (1962) 954): the floor's material loss in its share of the
    /// joint's compliance (<see cref="SupportLoss"/>) and the power the spring drives into the floor, an infinite
    /// plate of point mobility 1 / (8 sqrt(B m'')), k Re(Y) / omega (Cremer, Heckl and Petersson, Structure-Borne
    /// Sound, 3rd ed., 2005, section 5.3). A low mode the contact pins loses nearly the old whole-joint figure; a
    /// kHz mode, far stiffer than three small contacts, keeps most of its ring. A pile (carpet, grass, gravel)
    /// takes the thing into it along its whole face, so there the whole mode is in the joint, as before.
    /// </summary>
    public static float RestingLoss(MaterialProperties material, MaterialProperties floor, float floorThicknessMetres,
                                    float weightNewtons, float contactRadiusMetres, float modalMassKg,
                                    float shapeAtContact, float hz)
    {
        if (floor.Porous || !(hz > 0f)) return SupportLoss(material, floor, hz);
        if (floor.YoungsModulusGPa <= 0f) return 0f;
        float ei = MathF.Max(1e5f, material.YoungsModulusGPa * 1e9f);
        float ef = MathF.Max(1e5f, floor.YoungsModulusGPa * 1e9f);
        float nui = material.Poisson, nuf = floor.Poisson;
        float eStar = 1f / ((1f - nui * nui) / ei + (1f - nuf * nuf) / ef);
        float load = MathF.Max(1e-3f, weightNewtons) / RestingPoints;
        float radius = MathF.Max(0.0005f, contactRadiusMetres);
        float stiffness = MathF.Cbrt(6f * load * radius * eStar * eStar);

        float h = floor.BuiltThicknessMetres > 0f ? floor.BuiltThicknessMetres : MathF.Max(0.005f, floorThicknessMetres);
        float rigidity = ef * h * h * h / (12f * (1f - nuf * nuf));
        float mobility = 1f / (8f * MathF.Sqrt(rigidity * MathF.Max(1f, floor.DensityKgM3) * h));

        float omega = MathF.Tau * hz;
        float contactLoss = SupportLoss(material, floor, hz) + stiffness * mobility / omega;
        float held = RestingPoints * shapeAtContact * shapeAtContact * stiffness;
        float share = held / (omega * omega * MathF.Max(1e-4f, modalMassKg) + held);
        return share * contactLoss;
    }

    /// <summary>
    /// The floor's own ring under a blow, in the units of a free mode's gain (<see cref="Landed"/>): the same law,
    /// the blow's spectrum at the floor's note times omega sqrt(sigma A) over the modal mass. The floor is a
    /// <paramref name="width"/> by <paramref name="height"/> plate <paramref name="thickness"/> thick, met at no
    /// particular point (its shape's mean square, one), radiating from its top face only (the other is in the
    /// ground or the room below), so no dipole cancels it; its modal mass is its whole mass for that shape, rho t a b.
    /// </summary>
    public static float FloorGain(MaterialProperties floor, float width, float height, float thickness, float hz,
                                  float contactSeconds)
    {
        float rho = MathF.Max(1f, floor.DensityKgM3);
        float e = floor.YoungsModulusGPa * 1e9f;
        if (!(hz > 0f) || e <= 0f || width <= 0f || height <= 0f || thickness <= 0f) return 0f;
        float area = width * height;
        float sigma = PlateSigma(hz, WallTransmission.CriticalHz(e, rho, thickness), width, height);
        float modal = rho * thickness * area;
        return ForceSpectrum(hz, contactSeconds) * MathF.Tau * hz * MathF.Sqrt(sigma * area) / modal;
    }

    // ── The contact ─────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// How long two things are in contact, seconds: Hertz, t = 2.87 (m*^2 / (R E*^2 v))^1/5, with m* the reduced
    /// mass, 1/E* = (1 - nu1^2)/E1 + (1 - nu2^2)/E2 and v the closing speed (Johnson, Contact Mechanics, 1985,
    /// section 11.4; the same law as Hydrometeors.HertzSeconds). <paramref name="radiusM"/> is the contact's
    /// radius of curvature; <see cref="ItemShape.ContactRadiusMetres"/> is the face's half-thickness.
    /// </summary>
    public static float ContactSeconds(MaterialProperties a, MaterialProperties b, float massA, float massB,
                                       float radiusM, float closingSpeed)
    {
        float ea = MathF.Max(1e5f, a.YoungsModulusGPa * 1e9f);
        float eb = MathF.Max(1e5f, b.YoungsModulusGPa * 1e9f);
        float nua = a.Poisson, nub = b.Poisson;
        float eStar = 1f / ((1f - nua * nua) / ea + (1f - nub * nub) / eb);
        float ma = MathF.Max(0.001f, massA), mb = MathF.Max(0.001f, massB);
        float reduced = ma * mb / (ma + mb);
        float r = MathF.Max(0.0005f, radiusM);
        float v = MathF.Max(0.05f, closingSpeed);
        float tau = 2.87f * MathF.Pow(reduced * reduced / (r * eStar * eStar * v), 0.2f);
        return Math.Clamp(tau, 0.00005f, 0.05f);
    }

    /// <summary>The corner a contact this long has nothing above, Hz: a blow is only as bright as it is short
    /// (the same 1/tau as Footsteps.ImpactCornerHz).</summary>
    public static float ContactHz(float seconds) => Math.Clamp(1f / MathF.Max(1e-5f, seconds), 45f, 8000f);
}
