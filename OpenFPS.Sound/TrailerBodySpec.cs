using System.Collections.Generic;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Physics;

namespace OpenFPS.Sound;

/// <summary>
/// The empty dry van's box as a resonator (docs/TRAILER.md section 4 and stage 5): flat aluminium side
/// panels and roof between posts, an oak floor, low damping and an open, undamped empty cavity. A
/// dedicated type because VehicleBody has one material and thickness for every panel and cabin fields a
/// trailer does not have; the plate, loss and cavity laws are the same ones.
/// </summary>
public sealed record TrailerBodySpec
{
    /// <summary>One flat panel group: its material, the free spans between its stiffeners, and its thickness.</summary>
    public readonly record struct Panel(string Material, float WidthMetres, float HeightMetres, float ThicknessMetres);

    /// <summary>24 in posts and roof bows (docs/TRAILER.md section 1; period spacing to confirm).</summary>
    public const float PostSpacingMetres = 24f * 0.0254f;
    /// <summary>0.040 in thin aluminium sheet (docs/TRAILER.md section 1 roof, current Hale sheet; side thickness not given, same sheet, to confirm).</summary>
    public const float AluminiumSheetThicknessMetres = 0.040f * 0.0254f;
    /// <summary>10 in laminated oak planks (docs/TRAILER.md section 1, measured 1990 Stoughton).</summary>
    public const float FloorPlankWidthMetres = 10f * 0.0254f;
    /// <summary>Crossmembers about 12 in centres (docs/TRAILER.md section 1 floor support, current Roadlinx, to confirm).</summary>
    public const float FloorBeamSpacingMetres = 12f * 0.0254f;
    /// <summary>1 1/4 in laminated oak floor (docs/TRAILER.md section 1, measured 1990 Stoughton).</summary>
    public const float FloorThicknessMetres = 1.25f * 0.0254f;
    /// <summary>Sides stand about 2.84 m above the 50 in deck (docs/TRAILER.md section 1; both figures in TrailerGeometry).</summary>
    public const float SideHeightMetres = TrailerGeometry.BodyHeightMetres - TrailerGeometry.DeckHeightMetres;

    /// <summary>The panel groups: both flat sides, the thin roof, and the oak floor.</summary>
    public IReadOnlyList<Panel> Panels { get; init; } = DefaultPanels;

    /// <summary>Fitted loss added to each panel material's own: a riveted, undamped aluminium van panel rings long.</summary>
    public float PanelLoss { get; init; } = 0.020f;
    /// <summary>How much of the road and strike pressure reaches the body structure.</summary>
    public float Coupling { get; init; } = 0.35f;
    /// <summary>Whether the panels are the walls of a sealed volume, so their low modes radiate instead of cancelling.</summary>
    public bool SealedBox { get; init; } = true;

    /// <summary>Inside length of the empty cavity, metres.</summary>
    public float CavityLengthM { get; init; } = TrailerGeometry.BodyLengthMetres;
    /// <summary>Inside width of the empty cavity, metres.</summary>
    public float CavityWidthM { get; init; } = TrailerGeometry.BodyWidthMetres;
    /// <summary>Inside height above the floor, metres.</summary>
    public float CavityHeightM { get; init; } = SideHeightMetres;
    /// <summary>Average absorption of the empty cavity: the 1/4 in plywood lining (docs/TRAILER.md section 1).</summary>
    public float CavityAbsorption { get; init; } = AcousticRegistry.GetProperties("Plywood").Absorption;
    /// <summary>How much of the cavity's resonance reaches outside; one for an open, empty box.</summary>
    public float CavityLeak { get; init; } = 1f;

    /// <summary>How many modes to run, loudest first.</summary>
    public int MaxModes { get; init; } = 16;

    private static readonly Panel[] DefaultPanels =
    {
        // Two flat aluminium sides, 24 in between posts and about 2.84 m above the floor (docs/TRAILER.md section 1).
        new("Aluminium", PostSpacingMetres, SideHeightMetres, AluminiumSheetThicknessMetres),
        // The thin aluminium roof, 24 in between bows and 2.5908 m across (docs/TRAILER.md section 1).
        new("Aluminium", PostSpacingMetres, TrailerGeometry.BodyWidthMetres, AluminiumSheetThicknessMetres),
        // The oak floor, 10 in planks on crossmembers at 12 in centres (docs/TRAILER.md section 1).
        new("Oak", FloorPlankWidthMetres, FloorBeamSpacingMetres, FloorThicknessMetres),
    };

    /// <summary>The 48 ft, 102 in, 13 ft 6 in dry van's empty box (docs/TRAILER.md section 1 and 4).</summary>
    public static TrailerBodySpec DryVan48 => new();

    /// <summary>Speed of sound in the box's air, m/s (the cabin law's figure).</summary>
    private const float CavitySpeedOfSound = 343f;

    /// <summary>
    /// Every resonance of the box, strongest first, capped at <see cref="MaxModes"/>: each panel group's
    /// modes from <see cref="PanelAcoustics.Modes"/>, and the empty cavity's axial modes.
    /// </summary>
    public IReadOnlyList<BodyMode> Modes()
    {
        var modes = new List<BodyMode>();
        foreach (var panel in Panels ?? Array.Empty<Panel>())
        {
            if (panel.WidthMetres <= 0.05f || panel.HeightMetres <= 0.05f) continue;
            var material = AcousticRegistry.GetProperties(panel.Material);
            foreach (var mode in PanelAcoustics.Modes(material, panel.WidthMetres, panel.HeightMetres, panel.ThicknessMetres))
            {
                float decay = PanelAcoustics.RingSeconds(material, mode.Hz, PanelLoss);
                float radiation = SealedBox ? 1f : RadiationFactor(mode.Hz, 0.5f * MathF.Max(panel.WidthMetres, panel.HeightMetres));
                modes.Add(new BodyMode(mode.Hz, decay, mode.Weight * radiation));
            }
        }
        // The empty box's air booms too: Sabine's law, longer empty than loaded, not a fixed time.
        AddAxialModes(modes, CavityLengthM, CavityWidthM, CavityHeightM, CavityAbsorption, CavityLeak, 2.5f);
        modes.Sort((x, y) => y.Weight.CompareTo(x.Weight));
        if (modes.Count > MaxModes) modes.RemoveRange(MaxModes, modes.Count - MaxModes);
        return modes;
    }

    /// <summary>The box's impulse response through <see cref="TrailerBodyResonator"/>, for auditioning and measuring.</summary>
    public float[] ImpulseResponse(int sampleRate, float seconds = 0.25f)
    {
        int n = Math.Max(1, (int)(sampleRate * seconds));
        var bank = new TrailerBodyResonator(this, sampleRate);
        var ir = new float[n];
        ir[0] = bank.Process(1f);
        for (int i = 1; i < n; i++) ir[i] = bank.Process(0f);
        return ir;
    }

    /// <summary>How much of a panel mode's motion becomes sound, 0 to 1: (ka)² until the panel is about a
    /// wavelength across, as VehicleBody.RadiationFactor does.</summary>
    internal static float RadiationFactor(float hz, float radiusMetres)
    {
        float ka = 2f * MathF.PI * hz * MathF.Max(0.01f, radiusMetres) / CavitySpeedOfSound;
        return MathF.Min(1f, ka * ka);
    }

    /// <summary>Sabine's reverberation time for a volume and its absorbing surface, seconds.</summary>
    internal static float SabineSeconds(float volumeM3, float surfaceM2, float absorption)
        => 0.161f * volumeM3 / (MathF.Max(1e-3f, surfaceM2) * Math.Clamp(absorption, 0.02f, 0.95f));

    /// <summary>
    /// The axial modes of a box of air, with Sabine's decay clamped to the given range: a car's cabin is
    /// about a tenth of a second, enough to colour and too short to read as a room; a trailer's empty box
    /// rings longer.
    /// </summary>
    internal static void AddAxialModes(List<BodyMode> into, float length, float width, float height,
                                        float absorption, float leak, float maxSeconds)
    {
        if (length <= 0.1f || width <= 0.1f || height <= 0.1f) return;

        float volume = length * width * height;
        float surface = 2f * (length * width + length * height + width * height);
        float t60 = Math.Clamp(SabineSeconds(volume, surface, absorption), 0.02f, maxSeconds);

        // Axial modes only: the tangential and oblique ones are dense and weak, and a car's boom is axial.
        Span<float> spans = stackalloc float[] { length, width, height };
        foreach (float dim in spans)
        {
            float hz = CavitySpeedOfSound / (2f * dim);
            if (hz < PanelAcoustics.MinimumRingHz) continue;
            // No radiation factor (a cabin does not radiate by flexing); only the leak gets outside.
            into.Add(new BodyMode(hz, t60, Math.Clamp(leak, 0f, 1f)));
        }
    }
}

/// <summary>
/// The same parallel two-pole bank as <see cref="BodyResonator"/>, for a <see cref="TrailerBodySpec"/>'s
/// modes. Kept here because VehicleBody.cs is a door model source: editing it moves the door fingerprint,
/// and the trailer body must not.
/// </summary>
public sealed class TrailerBodyResonator
{
    private readonly float[] _a1, _a2, _b0, _y1, _y2;
    private readonly float _coupling;
    private float _x1, _x2;

    public int ModeCount => _b0.Length;

    public TrailerBodyResonator(TrailerBodySpec body, float sampleRate)
    {
        _coupling = Math.Clamp(body.Coupling, 0f, 1f);
        var modes = body.Modes();

        int n = modes.Count;
        _a1 = new float[n]; _a2 = new float[n]; _b0 = new float[n];
        _y1 = new float[n]; _y2 = new float[n];

        // Normalised against the strongest mode, not the sum, as BodyResonator is.
        float total = 0f;
        for (int i = 0; i < n; i++) total = MathF.Max(total, modes[i].Weight);
        if (total <= 0f) total = 1f;

        for (int i = 0; i < n; i++)
        {
            var mode = modes[i];
            float w = 2f * MathF.PI * mode.Hz / sampleRate;
            if (w >= MathF.PI) { _b0[i] = 0f; continue; }

            float r = MathF.Pow(10f, -3f / MathF.Max(1f, mode.DecaySeconds * sampleRate));
            r = Math.Clamp(r, 0f, 0.99999f);

            float a1 = 2f * r * MathF.Cos(w);
            float a2 = -r * r;

            float re = 1f - a1 * MathF.Cos(w) - a2 * MathF.Cos(2f * w);
            float im = a1 * MathF.Sin(w) + a2 * MathF.Sin(2f * w);
            float den = MathF.Sqrt(re * re + im * im);
            float num = MathF.Sqrt(2f - 2f * MathF.Cos(2f * w));

            _a1[i] = a1;
            _a2[i] = a2;
            _b0[i] = num > 1e-6f ? den / num * (mode.Weight / total) : 0f;
        }
    }

    /// <summary>The body's own contribution for one input sample, which the caller adds to the direct sound.</summary>
    public float Process(float x)
    {
        if (_coupling <= 0f) return 0f;

        float d = x - _x2;
        _x2 = _x1;
        _x1 = x;

        float sum = 0f;
        for (int i = 0; i < _b0.Length; i++)
        {
            float y = _b0[i] * d + _a1[i] * _y1[i] + _a2[i] * _y2[i];
            _y2[i] = _y1[i];
            _y1[i] = y;
            sum += y;
        }
        return sum * _coupling;
    }

    public void Reset()
    {
        Array.Clear(_y1);
        Array.Clear(_y2);
        _x1 = _x2 = 0f;
    }
}
