using System.Numerics;
using System.Text.Json;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// A car standing warm at idle, heard at the microphones of SAE J2889-1's stationary test, by octave, A-weighted
/// (docs/EXHAUST_CARDS.md, "The idle's body"). The AudioLab's `--idle-card` prints it beside the Volpe fleet's, and
/// IdleOctaveCardTests ratchets it; one file, so both read the same figures (the tests link it).
///
/// The path is the one `--car-fronts` uses (CarFrontSpike.Stationary): the engine voice as the game builds it, its
/// two taps (the front one with the block and the intake, the rear one with the pipe and the shell), each at a metre
/// from its place on the body and spread by 1/d from there. The microphones are the standard's: on the line across
/// the vehicle's front, 2 m either side of the centreline, 1.2 m up. The lab had no ground, so this adds the one the
/// pad is: a rigid plane, each tap mirrored in it (an image source, its own flight time), coherently. Both are
/// reported: free field is what the model was compared with in section 16.
/// </summary>
public static class IdleCardMeasure
{
    public static readonly int[] Bands = { 63, 125, 250, 500, 1000, 2000, 4000, 8000 };

    const int Rate = MixerQuality.DefaultRate, Block = 512;
    const float C = 343f;
    const int Welch = 1 << 16;

    /// <summary>One idle at the microphones: dB(A) per octave and in all, free field and over a hard ground, and the two taps
    /// over the ground on their own.</summary>
    public sealed record Result(double[] Free, double[] Ground, double[] FrontTap, double[] RearTap, double OverallFree, double OverallGround);

    /// <summary>The Volpe fleet's octave figures (idle_octave_card.json): the cars' levels per band, and the overall.</summary>
    public sealed record Card(double[][] Cars, double[] Overall)
    {
        public double Min(int band) => Cars[band].Min();
        public double Max(int band) => Cars[band].Max();
        public double Median(int band) { var s = Cars[band].OrderBy(x => x).ToArray(); return s[s.Length / 2]; }
        public double OverallMedian() { var s = Overall.OrderBy(x => x).ToArray(); return s[s.Length / 2]; }
    }

    public static Card LoadCard()
    {
        using var s = typeof(OpenFPS.Sound.SoundCards).Assembly.GetManifestResourceStream("OpenFPS.Sound.idle_octave_card.json")
                      ?? throw new InvalidOperationException("idle_octave_card.json is not embedded");
        using var doc = JsonDocument.Parse(s);
        var root = doc.RootElement;
        var cars = Bands.Select(b => root.GetProperty("cars").GetProperty(b.ToString()).EnumerateArray().Select(x => x.GetDouble()).ToArray()).ToArray();
        return new Card(cars, root.GetProperty("overallDbA").EnumerateArray().Select(x => x.GetDouble()).ToArray());
    }

    /// <summary>Whether the machine is one the fleet covers: a petrol car or light truck, by what it is.</summary>
    public static bool HasCard(VehicleProfile v) => VehicleClass.Of(v).Cnossos == 1 && v.Engine.Fuel != FuelType.Diesel;

    /// <param name="lab">The engine's levers, made for this vehicle (none: the game's).</param>
    /// <param name="seconds">How long it is measured, after three seconds warm.</param>
    public static Result Measure(VehicleProfile v, Func<VehicleProfile, LabLevers>? lab = null, float seconds = 8f)
    {
        var hearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();
        float half = v.LengthMetres * 0.5f;
        var tapF = new Vector3(0f, v.FrontTapHeight, v.FrontTapZ);
        var tapR = v.ExhaustSlot;
        int n = (int)(seconds * Rate / Block) * Block;
        var power = new double[4][];
        for (int k = 0; k < 4; k++) power[k] = new double[Bands.Length + 1];
        foreach (float side in new[] { -2f, 2f })
        {
            var voice = new EngineVoiceState(v, Rate, 11) { Hearing = hearing, TargetSpeed = 0f, SplitVoices = true, CompensateLevel = false };
            voice.PlaceAtSpeed(0f);
            voice.Revive();
            if (lab != null) voice.Engine.Lab = lab(v);
            var tap = new EngineTapState(voice);
            var mic = new Vector3(side, 1.2f, half);          // car frame: x right, y up, z forward
            voice.SetListener(mic - v.ExhaustSlot);
            var fb = new float[Block]; var rb = new float[Block];
            var front = new float[n]; var rear = new float[n];
            int warm = 3 * Rate / Block;
            float pa = voice.PascalsAtFullScale;
            for (int b = 0; b < warm + n / Block; b++)
            {
                voice.Produce(); tap.Render(fb); voice.Consume(rb);
                if (b < warm) continue;
                for (int i = 0; i < Block; i++) { front[(b - warm) * Block + i] = fb[i] * pa; rear[(b - warm) * Block + i] = rb[i] * pa; }
            }
            float[] At(float[] x, Vector3 from, bool image)
            {
                var p = image ? new Vector3(from.X, -from.Y, from.Z) : from;
                return Delay(x, Vector3.Distance(p, mic));
            }
            var fFree = At(front, tapF, false); var rFree = At(rear, tapR, false);
            var fImg = At(front, tapF, true); var rImg = At(rear, tapR, true);
            var free = new float[n]; var ground = new float[n]; var fGround = new float[n]; var rGround = new float[n];
            for (int i = 0; i < n; i++)
            {
                free[i] = fFree[i] + rFree[i];
                fGround[i] = fFree[i] + fImg[i]; rGround[i] = rFree[i] + rImg[i];
                ground[i] = fGround[i] + rGround[i];
            }
            int skip = (int)(0.1f * Rate);                    // flight times from the head of the buffer
            Add(power[0], free, skip); Add(power[1], ground, skip); Add(power[2], fGround, skip); Add(power[3], rGround, skip);
        }
        double[] Db(double[] p) => p.Select(x => 10 * Math.Log10(Math.Max(1e-30, x / 2) / 4e-10)).ToArray();   // two microphones, energy mean
        var f = Db(power[0]); var g = Db(power[1]); var ft = Db(power[2]); var rt = Db(power[3]);
        return new Result(f[..Bands.Length], g[..Bands.Length], ft[..Bands.Length], rt[..Bands.Length], f[^1], g[^1]);
    }

    /// <summary>The flight time and the spreading from a metre (1/d, not closer than half a metre).</summary>
    static float[] Delay(float[] x, float d)
    {
        int lag = (int)MathF.Round(d / C * Rate);
        float g = 1f / MathF.Max(0.5f, d);
        var y = new float[x.Length];
        for (int i = lag; i < x.Length; i++) y[i] = x[i - lag] * g;
        return y;
    }

    /// <summary>Adds a signal's A-weighted power in each octave (and in all, last) to <paramref name="acc"/>, by Welch's method: Hann windows of
    /// 1.4 s, half overlapped. The octave is the nominal one, edges at the centre over and times the square root of two, which is
    /// the third octaves summed (the cars' figures were added from third octaves) to a few hundredths of a decibel.</summary>
    static void Add(double[] acc, float[] x, int skip) => Add(acc, x, skip, Bands, AWeightPower);

    /// <summary>Octave levels of a pressure signal (pascals), unweighted and A-weighted, by the same Welch method as the card, for the
    /// car-fronts renders. Section 25 found that sox's default sinc band filter leaks the 31 and 63 Hz octaves into its 88 to 177 Hz band
    /// (a 15 dB lift there against 3.5 dB with an 8191 tap filter), so renders are judged here, not by sox.</summary>
    public static (int[] Bands, double[] Flat, double[] A) OctaveLevels(float[] x)
    {
        int[] bands = { 31, 63, 125, 250, 500, 1000, 2000, 4000 };
        var flat = new double[bands.Length + 1]; var a = new double[bands.Length + 1];
        Add(flat, x, (int)(0.1f * Rate), bands, _ => 1.0);
        Add(a, x, (int)(0.1f * Rate), bands, AWeightPower);
        double[] Db(double[] p) => p.Select(v => 10 * Math.Log10(Math.Max(1e-30, v) / 4e-10)).ToArray();
        return (bands, Db(flat)[..bands.Length], Db(a)[..bands.Length]);
    }

    /// <summary>Mean-square pressure (Pa squared) of a pressure signal in each octave of <paramref name="bands"/> and in all (last), by the
    /// card's Welch method, flat or A-weighted. For instruments that average several microphones by energy (`--idle-rear`).</summary>
    public static double[] OctavePower(float[] x, int[] bands, bool aWeighted)
    {
        var p = new double[bands.Length + 1];
        Add(p, x, (int)(0.1f * Rate), bands, aWeighted ? AWeightPower : (_ => 1.0));
        return p;
    }

    static void Add(double[] acc, float[] x, int skip, int[] Bands, Func<double, double> weight)
    {
        int hop = Welch / 2, count = 0;
        var re = new double[Welch]; var im = new double[Welch];
        var win = new double[Welch];
        double wsum = 0;
        for (int i = 0; i < Welch; i++) { win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Welch); wsum += win[i] * win[i]; }
        var band = new double[Bands.Length + 1];
        for (int at = skip; at + Welch <= x.Length; at += hop)
        {
            for (int i = 0; i < Welch; i++) { re[i] = x[at + i] * win[i]; im[i] = 0; }
            Fft(re, im);
            for (int k = 1; k < Welch / 2; k++)
            {
                double f = k * (double)Rate / Welch;
                // One-sided power spectrum: 2 |X|^2 over (N sum w^2) gives mean square per bin.
                double e = 2 * (re[k] * re[k] + im[k] * im[k]) / ((double)Welch * wsum) * weight(f);
                band[Bands.Length] += e;
                for (int b = 0; b < Bands.Length; b++)
                    if (f >= Bands[b] / Math.Sqrt(2) && f < Bands[b] * Math.Sqrt(2)) { band[b] += e; break; }
            }
            count++;
        }
        for (int b = 0; b < band.Length; b++) acc[b] += band[b] / Math.Max(1, count);
    }

    /// <summary>IEC 61672's A weighting as a power ratio, normalised to 1 at 1 kHz.</summary>
    static double AWeightPower(double f)
    {
        double f2 = f * f;
        double ra = 12194.0 * 12194 * f2 * f2 / ((f2 + 20.6 * 20.6) * Math.Sqrt((f2 + 107.7 * 107.7) * (f2 + 737.9 * 737.9)) * (f2 + 12194.0 * 12194));
        return ra * ra * Math.Pow(10, 0.2);
    }

    static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len;
            double wr0 = Math.Cos(ang), wi0 = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double wr = 1, wi = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    double xr = re[i + k + len / 2] * wr - im[i + k + len / 2] * wi, xi = re[i + k + len / 2] * wi + im[i + k + len / 2] * wr;
                    re[i + k + len / 2] = re[i + k] - xr; im[i + k + len / 2] = im[i + k] - xi;
                    re[i + k] += xr; im[i + k] += xi;
                    double t = wr * wr0 - wi * wi0; wi = wr * wi0 + wi * wr0; wr = t;
                }
            }
        }
    }
}
