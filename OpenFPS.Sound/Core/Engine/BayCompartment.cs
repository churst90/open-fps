using System.Numerics;

namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// The engine bay as a small reverberant room with holes in it, worked out per band: what gets out of it and how
/// long it rings (LabLevers.BayCompartmentLaw).
///
/// Every surface either sends sound out (the grille and the open floor take all of it; the bonnet passes its mass
/// law's share), soaks it up (the liners, by Delany and Bazley; bare metal and the engine at 0.05), or hands it back.
/// The energy balance gives the share that leaves, out / absorption (Beranek and Ver, enclosures), the same law as
/// <see cref="EngineBaySpec.Leakage"/> but per band, so a liner that takes the clatter lets the firing pulse's body
/// through. Of what leaves, the share that left on its first flight is the mean absorption ᾱ, since that flight meets
/// the walls in proportion to their areas and everything after it is the room's field; the field rings at Eyring's
/// decay, 0.161 V / (-S ln(1 - ᾱ)), smeared by all-passes spaced at the bay's mean free time, 4V / (S c).
/// </summary>
public sealed class BayCompartment
{
    /// <summary>The bands' crossovers and the frequency each band is judged at, Hz.</summary>
    private static readonly float[] Crossovers = { 250f, 1000f, 4000f };
    public static readonly float[] Centres = { 125f, 500f, 2000f, 8000f };

    /// <summary>Bare sheet metal and the engine's own castings: the spec's own figure.</summary>
    private const float BareAbsorption = 0.05f;

    /// <summary>The glass wool in an under-bonnet liner, metres: inside the under-15 µm Bies and Hansen fitted.</summary>
    private const float FibreDiameter = 7e-6f;

    /// <summary>The fleece facing on a liner, Pa s/m: the middle of the 300 to 1,800 Carcoustics give theirs. It is what
    /// lets a thin layer absorb; the fibre alone is too open for its depth.</summary>
    private const float FacingRayl = 1000f;

    /// <summary>Under-bonnet air, taken at room temperature: the liner's resistivity and the decay barely move with it.</summary>
    private const float AirKelvin = 293f;

    private readonly float[] _a = new float[3];
    private readonly float[] _dry = new float[4], _wet = new float[4];
    private readonly Allpasses _low, _high;
    private float _s0, _s1, _s2, _w0, _w1;

    /// <summary>Per band: the pressure share that gets out, the share of it that left on its first flight, and the
    /// field's decay, seconds. For tests and instruments.</summary>
    public (float Escape, float Direct, float T60)[] Bands { get; }

    public BayCompartment(EngineBaySpec bay, float sampleRate, int seed)
    {
        Bands = Law(bay);
        float dt = 1f / sampleRate;
        for (int k = 0; k < 3; k++) _a[k] = 1f - MathF.Exp(-2f * MathF.PI * Crossovers[k] * dt);
        for (int b = 0; b < 4; b++)
        {
            float e = MathF.Sqrt(Bands[b].Escape);
            _dry[b] = e * MathF.Sqrt(Bands[b].Direct);
            _wet[b] = e * MathF.Sqrt(1f - Bands[b].Direct);
        }
        float c = Gas.SoundSpeed(AirKelvin, Gas.GammaAir);
        float surface = Surface(bay);
        float freeTime = bay.VolumeM3 > 0f && surface > 0f ? 4f * bay.VolumeM3 / (surface * c) : 0.001f;
        var rng = new Random(seed * 7919 + 29);
        _low = new Allpasses(freeTime, MathF.Sqrt(Bands[0].T60 * Bands[1].T60), sampleRate, rng);
        _high = new Allpasses(freeTime, MathF.Sqrt(Bands[2].T60 * Bands[3].T60), sampleRate, rng);
    }

    /// <summary>One sample of the engine's noise in, what leaves the bay out (before the body shades it).</summary>
    public float Process(float x)
    {
        _s0 += (x - _s0) * _a[0];
        float b0 = _s0, rest = x - b0;
        _s1 += (rest - _s1) * _a[1];
        float b1 = _s1;
        rest -= b1;
        _s2 += (rest - _s2) * _a[2];
        float b2 = _s2, b3 = rest - b2;

        float low = _low.Process(b0 + b1), high = _high.Process(b2 + b3);
        _w0 += (low - _w0) * _a[0];
        _w1 += (high - _w1) * _a[2];
        return _dry[0] * b0 + _dry[1] * b1 + _dry[2] * b2 + _dry[3] * b3
             + _wet[0] * _w0 + _wet[1] * (low - _w0) + _wet[2] * _w1 + _wet[3] * (high - _w1);
    }

    /// <summary>The bay's inside surface, square metres: its openings, liners and bare metal (the bonnet's underside
    /// is lined or bare; its mass law is what passes through it, not more area).</summary>
    private static float Surface(EngineBaySpec bay)
        => bay.GrilleOpenM2 + bay.UndersideOpenM2 + bay.LinerM2 + bay.BareM2;

    /// <summary>The law per band (<see cref="Centres"/>). A spec without its inside described (no volume) leaks its flat
    /// <see cref="EngineBaySpec.Leakage"/> with nothing ringing.</summary>
    public static (float Escape, float Direct, float T60)[] Law(EngineBaySpec bay)
    {
        var bands = new (float, float, float)[Centres.Length];
        float surface = Surface(bay);
        float open = bay.GrilleOpenM2 + bay.UndersideOpenM2;
        if (bay.VolumeM3 <= 0f || surface <= 0f)
        {
            float flat = bay.Leakage;
            for (int b = 0; b < bands.Length; b++) bands[b] = (flat * flat, 1f, 0f);
            return bands;
        }
        for (int b = 0; b < bands.Length; b++)
        {
            float hz = Centres[b];
            float through = bay.CoverM2 * CoverTransmission(bay.CoverKgPerM2, hz);
            float absorption = open + through + bay.LinerM2 * LinerAbsorption(bay.LinerThicknessM, bay.LinerKgPerM2, hz)
                             + bay.BareM2 * BareAbsorption;
            float mean = Math.Clamp(absorption / surface, 1e-3f, 0.999f);
            float t60 = 0.161f * bay.VolumeM3 / (-surface * MathF.Log(1f - mean));
            bands[b] = (Math.Clamp((open + through) / absorption, 0f, 1f), mean, t60);
        }
        return bands;
    }

    /// <summary>The mass law at field incidence, 20 log10(m f) - 47 dB, as an energy share; no more than all of it
    /// below the law's reach.</summary>
    public static float CoverTransmission(float kgPerM2, float hz)
    {
        if (kgPerM2 <= 0f) return 1f;
        float tl = 20f * MathF.Log10(kgPerM2 * hz) - 47f;
        return tl <= 0f ? 1f : MathF.Pow(10f, -tl / 10f);
    }

    /// <summary>
    /// A rigid-backed fibre liner's random-incidence absorption: Delany and Bazley's impedance for a flow resistivity
    /// from Bies and Hansen's law for glass fibre, 3.18e-9 ρ^1.53 / d² (Applied Acoustics 13, 1980), behind its fleece
    /// facing as a resistance in series, then Paris's integral over angles for a locally reacting surface.
    /// </summary>
    public static float LinerAbsorption(float thicknessM, float kgPerM2, float hz)
    {
        if (thicknessM <= 0f || kgPerM2 <= 0f) return 0f;
        double bulk = kgPerM2 / thicknessM;
        double sigma = 3.18e-9 * Math.Pow(bulk, 1.53) / (FibreDiameter * FibreDiameter);
        double rho = Gas.Density(Gas.Atmosphere, AirKelvin), c = Gas.SoundSpeed(AirKelvin, Gas.GammaAir);
        double x = rho * hz / sigma, k0 = 2.0 * Math.PI * hz / c;
        var zc = new Complex(1.0 + 0.0571 * Math.Pow(x, -0.754), -0.087 * Math.Pow(x, -0.732));
        var kc = k0 * new Complex(1.0 + 0.0978 * Math.Pow(x, -0.700), -0.189 * Math.Pow(x, -0.595));
        // Zs = -i Zc cot(kc d), over the air's ρc.
        var z = FacingRayl / (rho * c) - Complex.ImaginaryOne * zc / Complex.Tan(kc * thicknessM);
        const int Steps = 90;
        double sum = 0;
        for (int i = 0; i < Steps; i++)
        {
            double theta = (i + 0.5) * (Math.PI / 2) / Steps;
            var zt = z * Math.Cos(theta);
            double r = Complex.Abs((zt - 1.0) / (zt + 1.0));
            sum += (1.0 - r * r) * Math.Sin(2.0 * theta);
        }
        // Delany and Bazley's fit runs out below X = 0.01, where it can give the layer a negative resistance.
        return (float)Math.Max(0.0, sum * (Math.PI / 2) / Steps);
    }

    /// <summary>Schroeder all-passes at the bay's mean free time, decaying at the field's T60: flat in energy, so the
    /// field's level is set by the band gains alone.</summary>
    private sealed class Allpasses
    {
        private static readonly float[] Spread = { 1f, 1.37f, 1.83f, 2.41f };
        private readonly float[][] _lines = new float[Spread.Length][];
        private readonly float[] _g = new float[Spread.Length];
        private readonly int[] _at = new int[Spread.Length];

        public Allpasses(float freeTime, float t60, float sampleRate, Random rng)
        {
            for (int k = 0; k < Spread.Length; k++)
            {
                int n = Math.Max(1, (int)(freeTime * Spread[k] * (0.9f + 0.2f * (float)rng.NextDouble()) * sampleRate));
                _lines[k] = new float[n];
                _g[k] = t60 > 0f ? Math.Clamp(MathF.Pow(10f, -3f * n / (sampleRate * t60)), 0f, 0.95f) : 0f;
            }
        }

        public float Process(float x)
        {
            for (int k = 0; k < _lines.Length; k++)
            {
                var line = _lines[k];
                int at = _at[k];
                float g = _g[k], y = -g * x + line[at];
                line[at] = x + g * y;
                _at[k] = at + 1 >= line.Length ? 0 : at + 1;
                x = y;
            }
            return x;
        }
    }
}
