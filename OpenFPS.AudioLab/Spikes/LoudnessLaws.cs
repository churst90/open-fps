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

    public static float Law(string law, float levelDb, float d) => law switch
    {
        "ear" => AtTheEar(levelDb, d),
        "knee" => Knee_(levelDb, d),
        _ => Today(levelDb, d),
    };

    /// <summary>A declared level that the shipped law would play, at this distance, as <paramref name="law"/> plays
    /// <paramref name="levelDb"/>: the way a render reaches an alternative law without touching the game.</summary>
    public static float EffectiveLevel(string law, float levelDb, float d)
    {
        if (law == "today") return levelDb;
        float target = Law(law, levelDb, d);
        float lo = 0f, hi = 260f;
        for (int i = 0; i < 60; i++)
        {
            float mid = 0.5f * (lo + hi);
            if (Today(mid, d) < target) lo = mid; else hi = mid;
        }
        return 0.5f * (lo + hi);
    }

    private sealed record Case(string Name, float LevelDb, float D, float Offset, string Life, string Source);

    /// <summary>--loudness-law: the table of the plan, by the real Loudness functions.</summary>
    public static int Table()
    {
        float fs = Loudness.DesignFullScaleDb;
        Console.WriteLine($"Design full scale {fs:F2} dB SPL for 0 dBFS; pivot {Pivot} dB; ceiling {Loudness.RenderCeilingDbAt(C):F1} dB; compression {C}");
        Console.WriteLine("Offset: -28 a recording or one-shot line (RMS under its full scale), -16 a physical voice, 0 an impulse (peak).");
        var cases = new List<Case>
        {
            new("talker 1 m", 90.35f, 1f, -28f, "62.4 sourced (ANSI S3.5)", "ANSI S3.5"),
            new("talker 5 m", 90.35f, 5f, -28f, "48.4 from 62.4 less 14", "arithmetic"),
            new("footsteps 1 m", Loudness.FootstepDb, 1f, -28f, "about 50 (memory)", "memory"),
            new("footsteps 10 m", Loudness.FootstepDb, 10f, -28f, "about 30 (memory)", "memory"),
            new("car cruise 7.5 m", 99.5f, 7.5f, -16f, "68 at 40 km/h, 70.6 at 50 (CNOSSOS, memory)", "memory"),
            new("car cruise 10 m", 99.5f, 10f, -16f, "66 to 68.6 (7.5 m less 2.5)", "arithmetic"),
            new("car cruise 30 m", 99.5f, 30f, -16f, "56 to 58.6 (7.5 m less 12)", "arithmetic"),
            new("rifle 5.56 5 m", Loudness.Rifle556Db, 5f, 0f, "151 peak (declared less spreading)", "declared"),
            new("rifle 5.56 20 m", Loudness.Rifle556Db, 20f, 0f, "139 peak", "declared"),
            new("rifle 5.56 100 m", Loudness.Rifle556Db, 100f, 0f, "125 peak", "declared"),
            new("glass breaking 5 m", 137f, 5f, 0f, "123 peak (survey 137 at 1 m, GlassFracture)", "declared"),
            new("siren 100 W 20 m", 129.7f, 20f, -16f, "103.5 less air (spec 120 at 3 m)", "arithmetic"),
            new("siren 100 W 400 m", 129.7f, 400f, -16f, "77.5 less air, 70-74 (spec 120 at 3 m)", "arithmetic"),
            new("window AC 3 m", 58f + 20f * MathF.Log10(3f), 3f, -16f, "58 at 3 m declared (ReferenceDb; the distance is assumed)", "declared"),
        };
        Console.WriteLine($"{"case",-20} {"real at ear",11} | {"today dBFS",10} {"SPL",6} | {"(b) dBFS",9} {"SPL",6} | {"(c) dBFS",9} {"SPL",6} | life");
        foreach (var c in cases)
        {
            float real = AtEar(c.LevelDb, c.D) + c.Offset;
            string row = $"{c.Name,-20} {real,11:F1} |";
            foreach (var law in new[] { "today", "ear", "knee" })
            {
                float x = Law(law, c.LevelDb, c.D);
                row += $" {x,10:F1} {fs + x + c.Offset,6:F1} |";
            }
            Console.WriteLine(row + " " + c.Life);
        }
        Console.WriteLine();
        Console.WriteLine("Falloff per doubling of distance, rifle 165 dB, 25 to 800 m: today / (b) / (c)");
        foreach (var d in new[] { 5f, 10f, 20f, 40f, 80f, 160f, 320f, 640f })
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {d,5:F0} m  {Today(165f, d),7:F1}  {AtTheEar(165f, d),7:F1}  {Knee_(165f, d),7:F1}"));
        Console.WriteLine("Per doubling, 99.5 dB car, 7.5 to 240 m: today / (b) / (c)");
        foreach (var d in new[] { 7.5f, 15f, 30f, 60f, 120f, 240f })
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  {d,5:F1} m  {Today(99.5f, d),7:F1}  {AtTheEar(99.5f, d),7:F1}  {Knee_(99.5f, d),7:F1}"));
        return 0;
    }
}
