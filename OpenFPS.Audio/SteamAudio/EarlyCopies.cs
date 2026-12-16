using System.Numerics;
using OpenFPS.Materials;
using OpenFPS.Acoustics;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// The early energy of the place you stand in that the placed copies already carry, so the traced
/// response can play the rest from the first reflection on without counting any of it twice. Starting
/// the trace at 50 ms left a gap after the copies (Cody, 2026-10-03: "a delay between when I clap and
/// when I hear the reflections"); see changes.md, "The room answers from its first reflection".
///
/// Steam Audio's trace is noise under an energy histogram of 10 ms bins, with no specular peaks to
/// gate, so the copies come out as energy: each copy's, band by band, the same share of every frame
/// within <see cref="ReachSeconds"/> of its bin's start, never more than the trace has there (the
/// hybrid room models' split, done after the fact). What a copy carries is what
/// RoomEchoes.Plan places for a sound at the listener. Nothing arrives before the
/// nearest surface's reflection: the trace's energy before it is moved to it.
/// </summary>
internal sealed class EarlyCopies
{
    /// <summary>Steam Audio's energy histogram bin: where a copy's energy can start in the trace.</summary>
    public const float TraceBinSeconds = 0.01f;
    /// <summary>How far past the start of its bin a copy's energy is looked for (--early-tail
    /// room=floor1.7: a 9.9 ms arrival spread over 0-28 ms of the trace).</summary>
    public const float ReachSeconds = 0.03f;

    /// <summary>The sample the first reflection arrives at (the nearest surface, there and back).</summary>
    public int FirstArrival { get; private set; }
    /// <summary>Each copy: when it arrives (sample) and its energy in each of SmoothTail's bands, in
    /// the trace's units (a direct sound at 1 m has energy 1).</summary>
    public readonly List<(int Sample, double[] Band)> Copies = new();

    private EarlyCopies(int first) { FirstArrival = first; }

    /// <summary>A reusable empty holder for the tracer's own thread.</summary>
    internal static EarlyCopies Create() => new(0);

    /// <summary>The copies' energy summed, per band.</summary>
    public double[] Total()
    {
        var t = new double[SmoothTail.Bands];
        TotalInto(t);
        return t;
    }

    /// <summary>As <see cref="Total"/>, into a kept array.</summary>
    internal void TotalInto(double[] t)
    {
        Array.Clear(t);
        foreach (var (_, band) in Copies) for (int b = 0; b < t.Length; b++) t[b] += band[b];
    }

    /// <summary>
    /// The copies placed round a sound at <paramref name="listener"/> in <paramref name="solids"/>, and
    /// where its first reflection lands. Null if nothing answers in the window. Any thread (the search
    /// keeps its scratch per thread).
    /// </summary>
    public static EarlyCopies? From(IReadOnlyList<EarlyReflections.Solid> solids, Vector3 listener, int sampleRate, float speedOfSound)
    {
        if (solids.Count == 0) return null;
        return FillInto(new EarlyCopies(0), solids, listener, sampleRate, speedOfSound,
                        new List<EarlyReflections.Arrival>(), new List<RoomEcho>());
    }

    /// <summary>As <see cref="From"/>, filling <paramref name="copies"/> and its lists for another trace
    /// on the same thread. Null if nothing answers, leaving the holder for the next call.</summary>
    internal static EarlyCopies? FillInto(EarlyCopies copies, IReadOnlyList<EarlyReflections.Solid> solids, Vector3 listener,
                                          int sampleRate, float speedOfSound,
                                          List<EarlyReflections.Arrival> found, List<RoomEcho> plan)
    {
        if (solids.Count == 0) return null;
        float c = speedOfSound;
        // A sound at the listener: the search wants the two a little apart.
        var src = listener + new Vector3(0f, 0f, 0.01f);
        float direct = Vector3.Distance(src, listener);
        EarlyReflections.Find(src, listener, solids, found, c, maxOrder: 2, keep: RoomEchoes.MaxEchoes * 2,
                              maxExtraPathMetres: RoomEchoes.WindowSeconds * c);
        if (found.Count == 0) return null;
        float nearest = float.MaxValue;
        foreach (var a in found) if (a.Order == 1) nearest = MathF.Min(nearest, a.PathLength);
        RoomEchoes.Plan(found, src, listener, direct, 1f, 1f, audible: false, plan);
        copies.FirstArrival = nearest < float.MaxValue ? (int)(nearest / c * sampleRate) : 0;
        int n = 0;
        foreach (var e in plan)
        {
            var band = n < copies.Copies.Count ? copies.Copies[n].Band : new double[SmoothTail.Bands];
            Energy(e, direct, sampleRate, band);
            var item = ((int)(e.Arrival.PathLength / c * sampleRate), band);
            if (n < copies.Copies.Count) copies.Copies[n] = item; else copies.Copies.Add(item);
            n++;
        }
        if (n < copies.Copies.Count) copies.Copies.RemoveRange(n, copies.Copies.Count - n);
        copies.Copies.Sort(static (x, y) => x.Sample.CompareTo(y.Sample));
        return copies;
    }

    /// <summary>One placed copy's energy per band, a sound at the listener: what the surfaces keep
    /// over the path's spreading, its mirror share and the mirror's loss at the top, plus a first
    /// order's wash.</summary>
    internal static double[] Energy(in RoomEcho e, float direct, int sampleRate)
    {
        var band = new double[SmoothTail.Bands];
        Energy(e, direct, sampleRate, band);
        return band;
    }

    private static void Energy(in RoomEcho e, float direct, int sampleRate, double[] band)
    {
        var shareOf = BandShareAt(sampleRate);
        var a = e.Arrival;
        // The arrival's gains are the surfaces' keep times direct / path: back to the keep.
        float back = a.PathLength / MathF.Max(1e-4f, direct);
        float kl = a.GainLow * back, km = a.GainMid * back, kh = a.GainHigh * back;
        float s = e.Scattering;
        var loss = ImageSource.SpecularBandLossDb(s, a.Order);
        double l2 = a.PathLength * (double)a.PathLength;
        for (int b = 0; b < band.Length; b++)
        {
            float hz = BandCentre(b);
            double keep = AcousticRegistry.AtFrequency(kl, km, kh, hz);
            double share;
            if (e.InVoice) share = 1.0;                                        // the voice's ground: all of it
            else
            {
                double mirror = RoomEchoes.MirrorShare(s, a.Order) * Math.Pow(10, AcousticRegistry.AtFrequency(loss.LowDb, 0f, loss.HighDb, hz) / 20);
                double wash = a.Order == 1 && s > 0.05f ? Math.Sqrt(s) : 0.0;
                share = mirror * mirror + wash * wash;
            }
            band[b] = shareOf[b] * keep * keep * share / l2;
        }
    }

    /// <summary>Each of SmoothTail's bands' share of a flat spectrum's energy at <paramref name="rate"/> (they
    /// sum to one), worked out once per rate. The top band runs to Nyquist, so the shares depend on the rate.</summary>
    internal static double[] BandShareAt(int rate)
    {
        var c = Volatile.Read(ref _bandShare);
        if (c != null && c.Rate == rate) return c.Share;
        var made = new RateShare(rate, MakeBandShare(rate));
        Volatile.Write(ref _bandShare, made);
        return made.Share;
    }
    private sealed record RateShare(int Rate, double[] Share);
    private static RateShare? _bandShare;

    private static double[] MakeBandShare(int rate)
    {
        var share = new double[SmoothTail.Bands];
        const int n = 8192;
        double sum = 0;
        for (int k = 0; k < n; k++)
        {
            double hz = (k + 0.5) * rate / 2.0 / n;
            for (int b = 0; b < share.Length; b++) { double p = SmoothTail.BandPower(b, hz, rate); share[b] += p; sum += p; }
        }
        for (int b = 0; b < share.Length; b++) share[b] /= sum;
        return share;
    }

    /// <summary>Band <paramref name="b"/>'s middle, Hz (geometric; the outer bands half and twice
    /// their one edge).</summary>
    internal static float BandCentre(int b)
    {
        var e = SmoothTail.EdgesHz;
        if (b == 0) return e[0] / 2f;
        if (b >= e.Length) return e[^1] * 2f;
        return MathF.Sqrt(e[b - 1] * e[b]);
    }

    /// <summary>
    /// Takes the copies' energy out of a trace's per-band frame energies <paramref name="e"/>
    /// ([band * frames + frame], frames of <paramref name="frame"/> samples), in place; adds what was
    /// taken, per band, to <paramref name="took"/>. Then moves whatever is left before the first
    /// reflection's frame into that frame. Energy is kept: the trace before = what is left plus what
    /// was taken.
    /// </summary>
    public void TakeFrom(double[] e, int frames, int frame, int sampleRate, double[]? took = null)
    {
        int bands = SmoothTail.Bands;
        int bin = Math.Max(1, (int)(TraceBinSeconds * sampleRate)), reach = (int)(ReachSeconds * sampleRate);
        foreach (var (sample, band) in Copies)
        {
            int from = sample / bin * bin;
            int f0 = Math.Min(frames - 1, from / frame), f1 = Math.Min(frames - 1, (from + reach) / frame);
            for (int b = 0; b < bands; b++)
            {
                // The same share of every frame in reach, so the trace keeps its envelope: taken from
                // the first frames on, the copies dug a hole where they ran out of reach.
                double have = 0;
                for (int f = f0; f <= f1; f++) have += e[b * frames + f];
                if (have <= 0) continue;
                double take = Math.Min(band[b], have), keep = 1.0 - take / have;
                for (int f = f0; f <= f1; f++) e[b * frames + f] *= keep;
                if (took != null) took[b] += take;
            }
        }
        int ff = Math.Min(frames - 1, FirstArrival / frame);
        for (int b = 0; b < bands; b++)
            for (int f = 0; f < ff; f++) { e[b * frames + ff] += e[b * frames + f]; e[b * frames + f] = 0; }
    }
}
