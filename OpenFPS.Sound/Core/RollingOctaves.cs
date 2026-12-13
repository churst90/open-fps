using System.Numerics;
using System.Runtime.CompilerServices;
using OpenFPS.Materials;

namespace OpenFPS.Sound.Core;

/// <summary>
/// Rolling noise as CNOSSOS-EU's octave bands (LabLevers.RollingByOctave, docs/VEHICLE_PARTS.md stage 1): each band at
/// its own speed law for the vehicle's category, with the road surface's correction, anchored to the tyre's declared
/// level at 20 m/s on the reference road. The bands are measurements of real tyres on real roads, tread and all, so
/// the tread's tone is inside them rather than on top.
/// </summary>
public static class RollingOctaves
{
    public const int Bands = 8;

    /// <summary>The octave bands' centres, Hz.</summary>
    public static readonly float[] CentreHz = { 63f, 125f, 250f, 500f, 1000f, 2000f, 4000f, 8000f };

    /// <summary>The speed both laws are quoted at, km/h.</summary>
    public const float ReferenceKmh = 70f;

    /// <summary>The speed the tyre's declared level is quoted at (TyreProfile.ReferenceDb), km/h.</summary>
    public const float AnchorKmh = 72f;

    // Rolling sound power per octave, L_WR = A_R + B_R lg(v/70), categories 1 to 3: Directive (EU) 2021/1226, Annex II
    // Table F-1 as amended (the EU figures of RIVM's erratum to report 2019-0023, 22 August 2019).
    private static readonly float[][] Ar =
    {
        new[] { 83.1f, 89.2f, 87.7f, 93.1f, 100.1f, 96.7f, 86.8f, 76.2f },
        new[] { 88.7f, 93.2f, 95.7f, 100.9f, 101.7f, 95.1f, 87.8f, 83.6f },
        new[] { 91.7f, 96.2f, 98.2f, 104.9f, 105.1f, 98.5f, 91.1f, 85.6f },
    };
    private static readonly float[][] Br =
    {
        new[] { 30.0f, 41.5f, 38.9f, 25.7f, 32.5f, 37.2f, 39.0f, 40.0f },
        new[] { 30.0f, 35.8f, 32.6f, 23.8f, 30.1f, 36.2f, 38.3f, 40.1f },
        new[] { 30.0f, 33.5f, 31.3f, 25.4f, 31.8f, 37.1f, 38.6f, 40.6f },
    };

    /// <summary>A road surface's correction to rolling noise, dL = alpha + beta lg(v/70) per octave and category, with
    /// the speed held to the range it was measured over.</summary>
    private sealed record Surface(float MinKmh, float MaxKmh, float[][] Alpha, float[] Beta);

    // RIVM report 2019-0023 section 16.30, Table F-4 as proposed, which gives the Dutch surfaces against CNOSSOS's
    // reference road (zero). A concrete street poured in place is broom-finished, so concrete is its "fine broomed
    // concrete"; exposed-aggregate ("brushed down") concrete is a motorway finish. The 9.80 is decibels.
    private static readonly Surface FineBroomedConcrete = new(70f, 120f, new[]
    {
        new[] { 8.0f, -0.7f, 4.8f, 2.2f, 1.2f, 2.6f, 1.5f, -0.6f },
        new[] { 0.2f, 8.6f, 7.1f, 3.2f, 3.6f, 3.1f, 0.7f, 0.1f },
        new[] { 0.1f, 9.80f, 7.4f, 3.2f, 3.1f, 2.4f, 0.4f, 0.0f },
    }, new[] { 7.6f, 3.2f, 2.0f });

    private static Surface? SurfaceOf(byte surface)
        => RoadSurfaces.TextureOf(surface) == RoadSurfaces.Texture.BroomedConcrete ? FineBroomedConcrete : null;

    /// <summary>Each category's total rolling power at the anchor speed on the reference road, as a sum of 10^(L/10).</summary>
    private static readonly double[] AnchorPower = Enumerable.Range(0, 3).Select(c =>
        Enumerable.Range(0, Bands).Sum(i => Math.Pow(10, (Ar[c][i] + Br[c][i] * Math.Log10(AnchorKmh / ReferenceKmh)) / 10))).ToArray();

    /// <summary>The table a VehicleClass category reads: 1 to 3 their own; a racing car (0) and a two-wheeler (4, whose
    /// rolling CNOSSOS folds into propulsion) the light vehicles'.</summary>
    public static int TableOf(int cnossos) => cnossos is 2 or 3 ? cnossos - 1 : 0;

    /// <summary>
    /// Each band's pressure at <paramref name="speedMs"/> on <paramref name="surface"/>, as a share of the anchored
    /// level's: the bands' powers at 72 km/h on the reference road sum to one.
    /// </summary>
    public static void Pressures(int table, byte surface, float speedMs, Span<float> pressure)
    {
        float kmh = MathF.Max(speedMs, 0.3f) * 3.6f;
        float lg = MathF.Log10(kmh / ReferenceKmh);
        var s = SurfaceOf(surface);
        float lgSurface = s == null ? 0f : MathF.Log10(Math.Clamp(kmh, s.MinKmh, s.MaxKmh) / ReferenceKmh);
        for (int i = 0; i < Bands; i++)
        {
            float db = Ar[table][i] + Br[table][i] * lg;
            if (s != null) db += s.Alpha[table][i] + s.Beta[table] * lgSurface;
            pressure[i] = (float)Math.Sqrt(Math.Pow(10, db / 10) / AnchorPower[table]);
        }
    }

    /// <summary>Whether the bank's coefficients at <paramref name="rate"/> are built. Building them takes tens of
    /// milliseconds, so a voice builds them ahead of its first sample (<see cref="Prepare"/>).</summary>
    public static bool Ready(float rate) => Coefficients.Built(rate);

    /// <summary>Builds the bank's coefficients at <paramref name="rate"/>.</summary>
    public static void Prepare(float rate) => Coefficients.At(rate);

    /// <summary>Starts building the coefficients at <paramref name="rate"/> on the thread pool, so the first vehicle
    /// heard does not wait for them; one made meanwhile waits for this build rather than starting its own (found in
    /// Resonance, 2026-12-10).</summary>
    public static Task PrepareSoon(float rate) => Task.Run(() => Coefficients.At(rate));

    /// <summary>
    /// One tyre's octave bands: each a sixth-order Butterworth high-pass at the band's lower edge and low-pass at its
    /// upper, scaled to unit RMS for the noise it is fed. The card falls 10 to 12 dB an octave above 1 kHz, and gentler
    /// skirts filled the quiet octaves past it from their loud neighbours. Each band has its own noise: fed one signal,
    /// neighbours cancel where they overlap, and eight bands at one level summed to 3.6 dB instead of 9. The tyre's
    /// noise is the first band's and seeds the others', so the bank is as repeatable as the tyre and no two tyres share
    /// a band. A band's skirts still reach its neighbours' octaves (4 kHz read 4 dB over the card beside 1 and 2 kHz), so
    /// the powers asked for are solved through the bank's own leakage when they change: each octave then reads
    /// what the card gives it. Its state is its own; the coefficients are shared by every bank at a rate.
    /// </summary>
    public sealed class Bank
    {
        public readonly float Rate;
        private readonly Coefficients _c;
        /// <summary>The filter states by stage then band: a stage's eight bands are the sample's vector lanes.</summary>
        private readonly float[] _z0 = new float[Coefficients.Stages * Bands];
        private readonly float[] _z1 = new float[Coefficients.Stages * Bands];
        private uint _seed = 0x9E3779B9u;
        private readonly float[] _asked = new float[Bands];
        private readonly float[] _gain = new float[Bands];

        public Bank(float rate) { Rate = rate; _c = Coefficients.At(rate); }

        /// <summary>The bands' sum for one sample of noise uniform in [-1, 1], each at its <paramref name="pressure"/>.
        /// <paramref name="pulse"/> is fed to every band alike on top of each band's noise taken down to
        /// <paramref name="keep"/>: the tread's block edges (TreadPitches), which at the noise's power per hertz leave
        /// the octaves above the block rate where the card puts them.</summary>
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public float Next(float noise, ReadOnlySpan<float> pressure, float pulse = 0f, float keep = 1f)
        {
            bool mixed = pulse != 0f || keep != 1f;
            if (!pressure.SequenceEqual(_asked)) Solve(pressure);
            var c = _c;
            float sum = 0f;
            uint r = _seed ^ BitConverter.SingleToUInt32Bits(noise);
            if (r == 0) r = 0x9E3779B9u;
            // Each band's own noise, drawn in the same order the band loop drew it.
            Span<float> x = stackalloc float[Bands];
            x[0] = noise;
            for (int i = 1; i < Bands; i++)
            {
                r ^= r << 13; r ^= r >> 17; r ^= r << 5;
                x[i] = (r >> 8) * (2f / 16777216f) - 1f;
            }
            if (mixed)
                for (int i = 0; i < Bands; i++) x[i] = x[i] * keep + pulse;
            // One stage at a time, the eight bands as vector lanes: each lane's arithmetic is the scalar
            // loop's, the vectors only do the same work on eight bands at once. The state is kept by stage.
            var z0 = _z0; var z1 = _z1;
            var kb = c.KByStage;
            int w = Vector<float>.Count;
            for (int j = 0; j < Coefficients.Stages; j++)
            {
                int b0 = (j * 5 + 0) * Bands, b1 = (j * 5 + 1) * Bands, b2 = (j * 5 + 2) * Bands;
                int a1 = (j * 5 + 3) * Bands, a2 = (j * 5 + 4) * Bands;
                int zs = j * Bands;
                int i = 0;
                for (; i + w <= Bands; i += w)
                {
                    var xv = new Vector<float>(x[i..]);
                    var y = new Vector<float>(kb.AsSpan(b0 + i)) * xv + new Vector<float>(z0.AsSpan(zs + i));
                    var z1v = new Vector<float>(z1.AsSpan(zs + i));
                    var nz0 = new Vector<float>(kb.AsSpan(b1 + i)) * xv - new Vector<float>(kb.AsSpan(a1 + i)) * y + z1v;
                    var nz1 = new Vector<float>(kb.AsSpan(b2 + i)) * xv - new Vector<float>(kb.AsSpan(a2 + i)) * y;
                    nz0.CopyTo(z0.AsSpan(zs + i)); nz1.CopyTo(z1.AsSpan(zs + i));
                    y.CopyTo(x[i..]);
                }
                for (; i < Bands; i++)
                {
                    float xi = x[i];
                    float y = kb[b0 + i] * xi + z0[zs + i];
                    z0[zs + i] = kb[b1 + i] * xi - kb[a1 + i] * y + z1[zs + i];
                    z1[zs + i] = kb[b2 + i] * xi - kb[a2 + i] * y;
                    x[i] = y;
                }
            }
            for (int i = 0; i < Bands; i++)
                sum += x[i] * c.Unit[i] * _gain[i];
            _seed = r;
            return sum;
        }

        /// <summary>The gains whose octaves, leakage and all, are the powers asked for. A band its neighbours already
        /// overfill is silenced and its octave left to them, and the rest solved again: the other octaves stay exact.</summary>
        private void Solve(ReadOnlySpan<float> pressure)
        {
            pressure.CopyTo(_asked);
            Span<bool> on = stackalloc bool[Bands];
            on.Fill(true);
            Span<int> at = stackalloc int[Bands];
            Span<double> m = stackalloc double[Bands * (Bands + 1)];
            for (int pass = 0; pass < Bands; pass++)
            {
                int n = 0;
                for (int i = 0; i < Bands; i++) if (on[i]) at[n++] = i;
                // Rows are octaves, columns bands, the last column the power asked of the octave.
                for (int r = 0; r < n; r++)
                {
                    for (int c = 0; c < n; c++) m[r * (n + 1) + c] = _c.Share[at[r] * Bands + at[c]];
                    m[r * (n + 1) + n] = pressure[at[r]] * (double)pressure[at[r]];
                }
                Eliminate(m, n);
                bool negative = false;
                for (int r = 0; r < n; r++)
                {
                    double g = m[r * (n + 1) + n];
                    if (g < 0) { on[at[r]] = false; negative = true; }
                }
                if (negative) continue;
                _gain.AsSpan().Clear();
                for (int r = 0; r < n; r++) _gain[at[r]] = (float)Math.Sqrt(m[r * (n + 1) + n]);
                return;
            }
            _gain.AsSpan().Clear();
        }

        // Gauss-Jordan with partial pivoting on an n by n+1 augmented matrix; the last column ends as the solution.
        private static void Eliminate(Span<double> m, int n)
        {
            int w = n + 1;
            for (int c = 0; c < n; c++)
            {
                int pivot = c;
                for (int r = c + 1; r < n; r++) if (Math.Abs(m[r * w + c]) > Math.Abs(m[pivot * w + c])) pivot = r;
                if (pivot != c)
                    for (int j = 0; j < w; j++) (m[c * w + j], m[pivot * w + j]) = (m[pivot * w + j], m[c * w + j]);
                double d = m[c * w + c];
                for (int j = 0; j < w; j++) m[c * w + j] /= d;
                for (int r = 0; r < n; r++)
                {
                    if (r == c) continue;
                    double f = m[r * w + c];
                    if (f == 0) continue;
                    for (int j = 0; j < w; j++) m[r * w + j] -= f * m[c * w + j];
                }
            }
        }
    }

    /// <summary>The bank's coefficients at one rate: per band two high-pass sections then two low-pass, each b0 b1 b2 a1 a2
    /// over a0.</summary>
    private sealed class Coefficients
    {
        // A sixth-order Butterworth filter as three second-order sections, each side.
        private static readonly double[] SectionQ = { 0.51763809, 0.70710678, 1.93185165 };
        private const int Sections = 3;
        public const int Stages = 2 * Sections;

        public readonly float[] K = new float[Bands * Stages * 5];
        /// <summary>The same coefficients by stage then band then b0 b1 b2 a1 a2, so a stage's bands load as one vector.</summary>
        public readonly float[] KByStage = new float[Stages * 5 * Bands];
        public readonly float[] Unit = new float[Bands];
        // Each band's share of its power falling in each octave, row the octave, column the band.
        public readonly double[] Share = new double[Bands * Bands];

        // Lazy, so voices built at once on several threads wait for one build instead of each making its own.
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<float, Lazy<Coefficients>> _byRate = new();
        public static Coefficients At(float rate) => _byRate.GetOrAdd(rate, static r => new Lazy<Coefficients>(() => new Coefficients(r))).Value;
        public static bool Built(float rate) => _byRate.TryGetValue(rate, out var c) && c.IsValueCreated;

        private Coefficients(float rate)
        {
            for (int i = 0; i < Bands; i++)
            {
                double lo = CentreHz[i] / Math.Sqrt(2), hi = CentreHz[i] * Math.Sqrt(2);
                int b = i * Stages;
                for (int j = 0; j < Sections; j++)
                {
                    Set((b + j) * 5, lo, rate, SectionQ[j], high: true);
                    // An edge near the Nyquist frequency is no edge: the band runs to the top.
                    if (hi < 0.45 * rate) Set((b + Sections + j) * 5, hi, rate, SectionQ[j], high: false);
                    else K[(b + Sections + j) * 5] = 1f;
                }
                // White noise's power through the band is its impulse response's energy; uniform noise has a third.
                var z = new double[Stages * 2];
                double e = 0;
                for (int t = 0, n = (int)rate; t < n; t++)
                {
                    double x = t == 0 ? 1 : 0;
                    for (int j = 0; j < Stages; j++)
                    {
                        int k = (b + j) * 5;
                        double y = K[k] * x + z[j * 2];
                        z[j * 2] = K[k + 1] * x - K[k + 3] * y + z[j * 2 + 1];
                        z[j * 2 + 1] = K[k + 2] * x - K[k + 4] * y;
                        x = y;
                    }
                    e += x * x;
                }
                Unit[i] = (float)(1 / Math.Sqrt(Math.Max(1e-30, e / 3)));
            }
            // The sample loop's layout, filled once after every band's coefficients are set.
            for (int i = 0; i < Bands; i++)
                for (int j = 0; j < Stages; j++)
                    for (int q = 0; q < 5; q++)
                        KByStage[(j * 5 + q) * Bands + i] = K[(i * Stages + j) * 5 + q];
            Leakage(rate);
        }

        // Each band's power spectrum on a 1 Hz grid, summed per octave as a share of its whole.
        private void Leakage(float rate)
        {
            for (int i = 0; i < Bands; i++)
            {
                double all = 0;
                var inOctave = new double[Bands];
                for (double f = 1; f < rate / 2; f += 1)
                {
                    double w = 2 * Math.PI * f / rate, power = 1;
                    for (int j = 0; j < Stages; j++)
                    {
                        int k = (i * Stages + j) * 5;
                        var zi = System.Numerics.Complex.FromPolarCoordinates(1, -w);
                        var num = K[k] + K[k + 1] * zi + K[k + 2] * zi * zi;
                        var den = 1 + K[k + 3] * zi + K[k + 4] * zi * zi;
                        power *= (num / den).Magnitude * (num / den).Magnitude;
                    }
                    all += power;
                    for (int o = 0; o < Bands; o++)
                        if (f >= CentreHz[o] / Math.Sqrt(2) && f < CentreHz[o] * Math.Sqrt(2)) { inOctave[o] += power; break; }
                }
                for (int o = 0; o < Bands; o++) Share[o * Bands + i] = inOctave[o] / all;
            }
        }

        private void Set(int k, double hz, float rate, double q, bool high)
        {
            double w = 2 * Math.PI * hz / rate, cos = Math.Cos(w), a = Math.Sin(w) / (2 * q), a0 = 1 + a;
            double b0 = high ? (1 + cos) / 2 : (1 - cos) / 2, b1 = high ? -(1 + cos) : 1 - cos;
            K[k] = (float)(b0 / a0); K[k + 1] = (float)(b1 / a0); K[k + 2] = (float)(b0 / a0);
            K[k + 3] = (float)(-2 * cos / a0); K[k + 4] = (float)((1 - a) / a0);
        }
    }
}
