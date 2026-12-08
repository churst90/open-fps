namespace OpenFPS.Environment;

/// <summary>
/// The ripples a wind raises on a body of water, as a few dozen trains of waves for the pictures to draw
/// (docs/GRAPHICS.md 7.2, step 5). How high and how long the sea is comes from <see cref="WindWaves.FetchLimited"/>;
/// its spread over frequency is JONSWAP's (Hasselmann et al. 1973), and each frequency's wavelength comes from the
/// dispersion of capillary-gravity waves, ω² = (g k + σ/ρ k³) tanh k h, so a fountain's centimetre ripples run as
/// fast as they do.
///
/// <para>The trains stand on a fixed grid, so a changing wind changes only how high each is and a ripple never jumps:
/// <see cref="Frequencies"/> frequencies a factor <see cref="Step"/> apart, each on two axes at right angles, turned
/// by the golden angle from the frequency below so no two line up. A train runs along its axis whichever way is
/// downwind, and its share of its frequency is cos² of its axis's angle to the wind, so the pair carries the whole of
/// it whatever the wind's direction; a train across the wind has none, which is where it turns round.</para>
/// </summary>
public static class WindRipples
{
    /// <summary>Frequencies on the grid, and trains (two for each).</summary>
    public const int Frequencies = 16;
    public const int Count = 2 * Frequencies;

    /// <summary>The lowest frequency, Hz, and the factor between neighbours: 0.6 to 12.4 Hz covers the peak of a
    /// pond's sea in a strong wind (about 1.4 Hz over 100 m at 15 m/s) down to the tail of a fountain's (4.5 Hz over
    /// 10 m at 4.5 m/s, its tail to 2.6 times that). A larger water's lower peak is not drawn.</summary>
    public const float LowestHz = 0.6f;
    public const float Step = 1.224f;

    /// <summary>Water's surface tension against air at 20 °C, N/m, and its density, kg/m³ (CRC Handbook).</summary>
    public const float WaterSurfaceTension = 0.0728f;
    public const float WaterDensity = 998.2f;

    /// <summary>JONSWAP's peak enhancement and its widths below and above the peak.</summary>
    private const float Gamma = 3.3f, SigmaBelow = 0.07f, SigmaAbove = 0.09f;

    // Golden angle: each frequency's axes turned this far from the one below.
    private static readonly float GoldenAngle = MathF.PI * (3f - MathF.Sqrt(5f));

    // The spectrum's shape integrated over f / fp: the variance is m0 = (Hm0 / 4)², so a train's share is its
    // shape over this.
    private static readonly double ShapeIntegral = IntegrateShape();

    /// <summary>One train: the way it runs (east, north; a unit vector), its wavenumber, rad/m, its angular frequency,
    /// rad/s, and its amplitude, m.</summary>
    public readonly record struct Wave(float East, float North, float Wavenumber, float Omega, float Amplitude);

    /// <summary>The frequency of grid line <paramref name="f"/>, Hz.</summary>
    public static float Hz(int f) => LowestHz * MathF.Pow(Step, f);

    /// <summary>The wavenumber of a wave of angular frequency <paramref name="omega"/> on water
    /// <paramref name="depthMetres"/> deep, rad/m: ω² = (g k + σ/ρ k³) tanh k h, by Newton's method from the
    /// deep-water gravity wave's.</summary>
    public static float Wavenumber(float omega, float depthMetres = float.PositiveInfinity)
    {
        const float tensionOverDensity = WaterSurfaceTension / WaterDensity;
        double g = WindWaves.Gravity, s = tensionOverDensity, w2 = (double)omega * omega;
        double h = float.IsFinite(depthMetres) && depthMetres > 0f ? depthMetres : double.PositiveInfinity;
        double k = w2 / g;
        for (int i = 0; i < 40; i++)
        {
            double t = double.IsPositiveInfinity(h) ? 1.0 : Math.Tanh(k * h);
            double dt = double.IsPositiveInfinity(h) ? 0.0 : h * (1.0 - t * t);
            double body = g * k + s * k * k * k;
            double f = body * t - w2, df = (g + 3.0 * s * k * k) * t + body * dt;
            double next = k - f / df;
            if (next <= 0) next = k / 2;
            if (Math.Abs(next - k) < 1e-7 * k) { k = next; break; }
            k = next;
        }
        return (float)k;
    }

    /// <summary>
    /// The trains a wind of <paramref name="u10"/> m/s at ten metres, blowing toward (<paramref name="downEast"/>,
    /// <paramref name="downNorth"/>), raises over <paramref name="fetchMetres"/> of water <paramref name="depthMetres"/>
    /// deep. Below <see cref="WindWaves.OnsetWind"/> every amplitude is nought: the water is glass.
    /// </summary>
    public static void Raise(float u10, float downEast, float downNorth, float fetchMetres, float depthMetres, Span<Wave> waves)
    {
        if (waves.Length < Count) throw new ArgumentException($"room for {Count} trains", nameof(waves));
        var (hm0, tp) = WindWaves.FetchLimited(u10, fetchMetres, depthMetres);
        float len = MathF.Sqrt(downEast * downEast + downNorth * downNorth);
        (downEast, downNorth) = len > 1e-6f ? (downEast / len, downNorth / len) : (1f, 0f);
        double m0 = hm0 * hm0 / 16.0, fp = tp > 0f ? 1.0 / tp : 0.0;
        double halfStep = Math.Sqrt(Step);
        for (int f = 0; f < Frequencies; f++)
        {
            float hz = Hz(f), omega = 2f * MathF.PI * hz;
            float k = Wavenumber(omega, depthMetres);
            // The variance in this line's band, hz / √Step to hz √Step: the peak is narrower than a band, so the
            // band is integrated rather than read at its middle.
            double share = 0;
            if (m0 > 0 && fp > 0)
                share = m0 * Band(hz / halfStep / fp, hz * halfStep / fp) / ShapeIntegral;
            float turn = f * GoldenAngle;
            for (int a = 0; a < 2; a++)
            {
                float angle = turn + a * MathF.PI / 2f;
                float east = MathF.Sin(angle), north = MathF.Cos(angle);
                float cos = east * downEast + north * downNorth;
                if (cos < 0f) { east = -east; north = -north; cos = -cos; }
                float amplitude = (float)Math.Sqrt(2.0 * share * cos * cos);
                waves[2 * f + a] = new Wave(east, north, k, omega, amplitude);
            }
        }
    }

    /// <summary>JONSWAP's shape at r = f / fp: r⁻⁵ e^(−1.25 r⁻⁴) γ^e^(−(r − 1)² / 2σ²).</summary>
    private static double Shape(double r)
    {
        if (r <= 0) return 0;
        double sigma = r <= 1 ? SigmaBelow : SigmaAbove;
        double peak = Math.Exp(-(r - 1) * (r - 1) / (2 * sigma * sigma));
        return Math.Pow(r, -5) * Math.Exp(-1.25 / (r * r * r * r)) * Math.Pow(Gamma, peak);
    }

    // The shape integrated from r = lo to hi, by midpoints on a log grid of n steps.
    private static double Band(double lo, double hi, int n = 12)
    {
        double a0 = Math.Log(lo), a1 = Math.Log(hi), sum = 0;
        for (int i = 0; i < n; i++)
        {
            double a = Math.Exp(a0 + (a1 - a0) * i / n), b = Math.Exp(a0 + (a1 - a0) * (i + 1) / n);
            sum += Shape(Math.Sqrt(a * b)) * (b - a);
        }
        return sum;
    }

    // From a fifth of the peak to fifty times it: what lies outside is under 1e-6 of it.
    private static double IntegrateShape() => Band(0.2, 50.0, 4000);
}
