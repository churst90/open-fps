using System.Numerics;

namespace OpenFPS.Sound.Core.Engine;

/// <summary>
/// A perforated core in a can of packing, as a lined duct: the packing is a rigid-backed layer of fibre whose
/// impedance and wavenumber are Delany and Bazley's ("Acoustical properties of fibrous absorbent materials", Applied
/// Acoustics 3 (1970) 105), and the core's plane wave sees it as its wall, kz² = k0² - 2 i k0 β / a (e^(iωt)). Below
/// the packing's corner the can's volume loads the core, so the wave in it is slower than sound and its impedance is
/// lower; above it the packing takes the wave. The perforate is taken as open (Lee's cores were 8 and 26 % open).
/// </summary>
internal static class PackedCore
{
    /// <summary>Texturized glass fibre at 100 kg/m³, Pa s/m², measured by Owens Corning to ASTM C522 (I. Lee, "Acoustic
    /// characteristics of perforated dissipative and hybrid silencers", Ohio State dissertation 2005, table 5.1).</summary>
    public const float FlowResistivity = 4896f;

    /// <summary>Where the slowness and the flat loss are read: the wall's own match (Pipe.SetGas).</summary>
    private const float LowHz = 150f;

    /// <summary>
    /// The core's slowness (sound's speed over the wave's), its flat gain per traverse, and the corner where the packing
    /// takes 3 dB more over <paramref name="length"/>: a one-pole's corner is by definition that point. The layer's depth
    /// is the can's volume over the core's wall, so its compliance at low frequency is the whole annulus's.
    /// </summary>
    public static (float Slowness, float Gain, float CornerHz) Fit(float coreRadius, float expansionRatio, float length,
        float kelvin, float gamma)
    {
        float depth = coreRadius * (MathF.Max(1f, expansionRatio) - 1f) / 2f;
        if (depth <= 1e-4f) return (1f, 1f, 48000f);
        var low = Wave(LowHz, coreRadius, depth, kelvin, gamma);
        float flatDb = Decibels(low.Imaginary, length);
        // The corner by halving: the loss rises with frequency through the packing's band.
        float lo = LowHz, hi = 12000f;
        if (Decibels(Wave(hi, coreRadius, depth, kelvin, gamma).Imaginary, length) - flatDb < 3f) return ((float)low.Real, Gain(flatDb), hi);
        for (int i = 0; i < 24; i++)
        {
            float mid = MathF.Sqrt(lo * hi);
            if (Decibels(Wave(mid, coreRadius, depth, kelvin, gamma).Imaginary, length) - flatDb < 3f) lo = mid; else hi = mid;
        }
        return ((float)low.Real, Gain(flatDb), MathF.Sqrt(lo * hi));
    }

    private static float Gain(float db) => MathF.Pow(10f, -db / 20f);
    private static float Decibels(double nepersPerMetre, float length) => (float)(Math.Abs(nepersPerMetre) * 8.686 * length);

    /// <summary>The core's axial wavenumber over the gas's free one: real part the slowness, imaginary times k0 the loss
    /// in nepers per metre.</summary>
    private static Complex Wave(float hz, float a, float depth, float kelvin, float gamma)
    {
        double c = Gas.SoundSpeed(kelvin, gamma), rho = Gas.Density(Gas.Atmosphere, kelvin);
        // Flow resistivity is Darcy's, so it scales with the gas's viscosity.
        double sigma = FlowResistivity * Gas.KinematicViscosity(kelvin) * rho / (Gas.KinematicViscosity(293f) * Gas.Density(Gas.Atmosphere, 293f));
        double x = rho * hz / sigma;
        double k0 = 2.0 * Math.PI * hz / c;
        var zc = new Complex(1.0 + 0.0571 * Math.Pow(x, -0.754), -0.087 * Math.Pow(x, -0.732));
        var kc = k0 * new Complex(1.0 + 0.0978 * Math.Pow(x, -0.700), -0.189 * Math.Pow(x, -0.595));
        // A rigid-backed layer: Zs = -i Zc cot(kc d), over the gas's ρc.
        var beta = Complex.ImaginaryOne * Complex.Tan(kc * depth) / zc;
        var kz = Complex.Sqrt(1.0 - 2.0 * Complex.ImaginaryOne * beta / (k0 * a));
        return new Complex(kz.Real, kz.Imaginary * k0);
    }
}
