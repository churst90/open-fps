using System.Globalization;
using OpenFPS.Sound;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// The candidate laws of docs/LOUDNESS_AT_THE_EAR.md, in the game's own units, beside the shipped one. The
/// shipped law is the real <see cref="Loudness.PlaceAt(float, float)"/>; the others are written here only,
/// so the game's behaviour and wire hash do not move. A level is "rendered dBFS": the digital level of the
/// source's declared buffer, as the mixer would play it before the master gain.
/// </summary>
public static partial class LoudnessLaws
{
    public const float C = Loudness.DefaultCompression;
    public static float Pivot => Loudness.PivotDb;
    /// <summary>The level at the ear, declared units, that plays at the pivot: the shipped mix's 70 dB at 0.45.</summary>
    public static float PivotRendered => Loudness.PivotRenderedDb;
    /// <summary>The knee of rule (c): where its upper slope starts, and the slope above it.</summary>
    public const float Knee = 95f, UpperSlope = 0.137f;

    /// <summary>The level at the ear, spherical spreading from the declared level at a metre, nothing closer than 1.2 m.</summary>
    public static float AtEar(float levelDb, float d) => levelDb - 20f * MathF.Log10(MathF.Max(d, Loudness.MinReferenceDistance));

    /// <summary>Rule (a), the shipped law: compressed at the source's reference distance, then 1/d at full rate.</summary>
    public static float Today(float levelDb, float d)
    {
        var (g, r) = Loudness.PlaceAt(levelDb, C);
        return 20f * MathF.Log10(g) + 20f * MathF.Log10(r / MathF.Max(d, r));
    }

    /// <summary>Rule (b): compression by the level at the ear, symmetric about the pivot, the slope c everywhere.</summary>
    public static float AtTheEar(float levelDb, float d)
        => MathF.Min(0f, PivotRendered + C * (AtEar(levelDb, d) - Pivot));

    /// <summary>Rule (c): the lift of a quiet source stays its own (as today), and the pull-down is by the level at the
    /// ear above the pivot, with a shallower slope above a knee so a gun does not need the limiter.</summary>
    public static float Knee_(float levelDb, float d)
    {
        float s = AtEar(levelDb, d);
        float sRef = AtEar(levelDb, Loudness.MinReferenceDistance);
        float x = s <= Pivot ? PivotRendered + (s - Pivot)
                : s <= Knee ? PivotRendered + C * (s - Pivot)
                : PivotRendered + C * (Knee - Pivot) + UpperSlope * (s - Knee);
        x += (1f - C) * MathF.Max(0f, Pivot - sRef);
        return MathF.Min(0f, x);
    }

    /// <summary>Rule (e): the compression is taken at the source's working distance <paramref name="w"/> instead of at the
    /// reference distance, then the real 1/d on both sides of it, at most 0 dBFS. A source with no working distance
    /// (<paramref name="w"/> at or under the 1.2 m floor) is the shipped law. Where nothing is capped this is the shipped
    /// law plus (1 - c) x 20 log10(w / 1.2) dB at every distance, for a source whose reference clamps to 1.2 m.</summary>
    public static float Working(float levelDb, float d, float w)
    {
        if (w <= Loudness.MinReferenceDistance) return Today(levelDb, d);
        float atW = C * (AtEar(levelDb, w) - Loudness.RenderCeilingDbAt(C));
        return MathF.Min(0f, atW + 20f * MathF.Log10(w / MathF.Max(d, Loudness.MinReferenceDistance)));
    }

    public static float Law(string law, float levelDb, float d, float w = 0f) => law switch
    {
        "ear" => AtTheEar(levelDb, d),
        "knee" => Knee_(levelDb, d),
        "work" => Working(levelDb, d, w),
        _ => Today(levelDb, d),
    };

    /// <summary>A declared level that the shipped law would play, at this distance, as <paramref name="law"/> plays
    /// <paramref name="levelDb"/>: the way a render reaches an alternative law without touching the game.</summary>
    public static float EffectiveLevel(string law, float levelDb, float d, float w = 0f)
    {
        if (law == "today") return levelDb;
        float target = Law(law, levelDb, d, w);
        float lo = 0f, hi = 260f;
        for (int i = 0; i < 60; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (Today(mid, d) < target) lo = mid; else hi = mid;
        }
        return 0.5f * (lo + hi);
    }

    /// <summary>Life: the level at the ear in dB SPL, and W, the working distance rule (e) declares (0: none).</summary>
    private sealed record Case(string Name, float LevelDb, float D, float Offset, float LifeSpl, string LifeNote, float W);

    private static string Err(float played, float life, float cap)
    {
        float target = MathF.Min(life, cap);
        return string.Create(CultureInfo.InvariantCulture, $"{played,6:F1} {played - target,+6:F1}{(life > cap ? "*" : " ")}");
    }

    /// <summary>--loudness-law: the table of the plan, by the real Loudness functions.</summary>
    public static int Table()
    {
        float fs = Loudness.DesignFullScaleDb;
        Console.WriteLine($"Design full scale {fs:F2} dB SPL for 0 dBFS; pivot {Pivot} dB; ceiling {Loudness.RenderCeilingDbAt(C):F1} dB; compression {C}");
        Console.WriteLine("Offset: -28 a recording or one-shot line (RMS under its full scale), -16 a physical voice, 0 an impulse (peak).");
        Console.WriteLine("Each law column: dB SPL played, then played - life. * : life is over what the case can play at 0 dBFS, so the error is against that.");
        const float car40 = 67.8f;      // CNOSSOS at 40 km/h, 7.5 m, from memory (section 5 of the plan)
        float CarLife(float d) => car40 - 20f * MathF.Log10(d / 7.5f);
        float Spread(float level, float d) => level - 20f * MathF.Log10(d);
        var cases = new List<Case>
        {
            new("talker 1 m", 90.35f, 1f, -28f, 62.35f, "ANSI S3.5", 0f),
            new("talker 5 m", 90.35f, 5f, -28f, 62.35f - 20f * MathF.Log10(5f), "62.35 less spreading", 0f),
            new("footsteps 1 m", Loudness.FootstepDb, 1f, -28f, 50f, "memory", 0f),
            new("footsteps 10 m", Loudness.FootstepDb, 10f, -28f, 30f, "memory", 0f),
            new("car cruise 7.5 m", 99.5f, 7.5f, -16f, CarLife(7.5f), "CNOSSOS 40 km/h", 7.5f),
            new("car cruise 10 m", 99.5f, 10f, -16f, CarLife(10f), "7.5 m less spreading", 7.5f),
            new("car cruise 30 m", 99.5f, 30f, -16f, CarLife(30f), "7.5 m less spreading", 7.5f),
            new("rifle 5.56 5 m", Loudness.Rifle556Db, 5f, 0f, Spread(Loudness.Rifle556Db, 5f), "declared less spreading", 0f),
            new("rifle 5.56 20 m", Loudness.Rifle556Db, 20f, 0f, Spread(Loudness.Rifle556Db, 20f), "declared less spreading", 0f),
            new("rifle 5.56 100 m", Loudness.Rifle556Db, 100f, 0f, Spread(Loudness.Rifle556Db, 100f), "declared less spreading", 0f),
            new("glass breaking 5 m", 137f, 5f, 0f, Spread(137f, 5f), "survey 137 at 1 m", 0f),
            new("siren 20 m (W 7.5)", 129.7f, 20f, -16f, 120f - 20f * MathF.Log10(20f / 3f), "spec 120 at 3 m", 7.5f),
            new("siren 400 m (W 7.5)", 129.7f, 400f, -16f, 72f, "spec, less air, 70-74", 7.5f),
            new("siren 20 m (W 100)", 129.7f, 20f, -16f, 120f - 20f * MathF.Log10(20f / 3f), "spec 120 at 3 m", 100f),
            new("siren 400 m (W 100)", 129.7f, 400f, -16f, 72f, "spec, less air, 70-74", 100f),
            new("window AC 3 m", 58f + 20f * MathF.Log10(3f), 3f, -16f, 58f, "declared (distance assumed)", 0f),
        };
        Console.WriteLine($"{"case",-26} {"W",5} | {"today",13} | {"(b)",13} | {"(c)",13} | {"(e)",13} | life");
        foreach (var c in cases)
        {
            float cap = fs + c.Offset;
            string row = $"{c.Name,-26} {(c.W > 0 ? c.W.ToString("F1", CultureInfo.InvariantCulture) : "-"),5} |";
            foreach (var law in new[] { "today", "ear", "knee", "work" })
                row += " " + Err(fs + Law(law, c.LevelDb, c.D, c.W) + c.Offset, c.LifeSpl, cap) + " |";
            Console.WriteLine(row + string.Create(CultureInfo.InvariantCulture, $" {c.LifeSpl:F1} ({c.LifeNote})"));
        }
        Console.WriteLine();
        Console.WriteLine("Rifle 165 dB, dBFS by distance: today / (b) / (c)   [(e) with no W is today]");
        foreach (var d in new[] { 5f, 10f, 20f, 40f, 80f, 160f, 320f, 640f })
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {d,5:F0} m  {Today(165f, d),7:F1}  {AtTheEar(165f, d),7:F1}  {Knee_(165f, d),7:F1}"));
        Console.WriteLine("Car 99.5 dB, dBFS by distance: today / (b) / (c) / (e, W 7.5)");
        foreach (var d in new[] { 1.2f, 2.5f, 4f, 7.5f, 15f, 30f, 60f, 120f, 240f })
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {d,5:F1} m  {Today(99.5f, d),7:F1}  {AtTheEar(99.5f, d),7:F1}  {Knee_(99.5f, d),7:F1}  {Working(99.5f, d, 7.5f),7:F1}"));
        Console.WriteLine("Siren 129.7 dB, dBFS by distance: today / (c) / (e, W 7.5) / (e, W 100) / (e, W 400)");
        foreach (var d in new[] { 3f, 8f, 20f, 32f, 100f, 200f, 400f, 800f })
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {d,5:F0} m  {Today(129.7f, d),7:F1}  {Knee_(129.7f, d),7:F1}  {Working(129.7f, d, 7.5f),7:F1}  {Working(129.7f, d, 100f),7:F1}  {Working(129.7f, d, 400f),7:F1}"));
        Console.WriteLine($"Lift of (e) over today for a source whose reference clamps to 1.2 m, while uncapped: (1 - c) 20 log10(W / 1.2): W 3 {(1f - C) * 20f * MathF.Log10(3f / 1.2f):F1} dB, 7.5 {(1f - C) * 20f * MathF.Log10(7.5f / 1.2f):F1} dB, 100 {(1f - C) * 20f * MathF.Log10(100f / 1.2f):F1} dB");
        return 0;
    }
}
