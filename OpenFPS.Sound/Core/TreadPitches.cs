using System.Collections.Concurrent;

namespace OpenFPS.Sound.Core;

/// <summary>
/// Where a tyre's tread blocks begin around its circumference (docs/VEHICLE_PARTS.md stage 1). Tyres are not
/// made with equal blocks: equal ones put all the pattern's sound into one tone at the block rate and its
/// harmonics (US3989780A), so makers place three or four block lengths in a sequence that spreads it.
/// The sequence and the three lengths for each class of tyre are US4823853A's: one 64-pitch sequence of small,
/// medium and large, at 17-21-26 for a passenger car, 18-21-25 for a light truck and 19-21-24 for a medium or
/// large truck. A tyre with another number of blocks takes the same sequence stretched or shrunk to it, so its
/// runs and its ratios stay the patent's.
/// </summary>
public static class TreadPitches
{
    /// <summary>US4823853A's 64-pitch passenger sequence, small, medium and large as 0, 1 and 2.</summary>
    internal static readonly byte[] Sequence = Parse(
        "SSMMLLLSSLMSLLSMSLLLLLMLMSSLMSMMLSSMMSMMLLSMSLMSMSSMLSSMLLLMLMMM");

    /// <summary>The three lengths each class of tyre uses, in the patent's units.</summary>
    internal static ReadOnlySpan<float> Lengths(TreadSpacing s) => s switch
    {
        TreadSpacing.Passenger => [17f, 21f, 26f],
        TreadSpacing.LightTruck => [18f, 21f, 25f],
        TreadSpacing.Truck => [19f, 21f, 24f],
        _ => [1f, 1f, 1f],
    };

    private static readonly ConcurrentDictionary<(TreadSpacing, int), float[]> Cache = new();

    /// <summary>The <paramref name="blocks"/> + 1 edges of the blocks as fractions of a turn, from 0 to 1.
    /// Built once for each spacing and count; call it where the voice is built, not where it plays.</summary>
    public static float[] Edges(TreadSpacing spacing, int blocks)
    {
        if (blocks <= 0) return [0f, 1f];
        return Cache.GetOrAdd((spacing, blocks), static k =>
        {
            var (s, n) = k;
            var len = Lengths(s);
            var at = new double[n + 1];
            for (int i = 0; i < n; i++) at[i + 1] = at[i] + len[Sequence[(int)((long)i * Sequence.Length / n)]];
            var e = new float[n + 1];
            for (int i = 0; i <= n; i++) e[i] = (float)(at[i] / at[n]);
            e[n] = 1f;
            return e;
        });
    }

    private static byte[] Parse(string s)
    {
        var b = new byte[s.Length];
        for (int i = 0; i < s.Length; i++) b[i] = s[i] switch { 'S' => 0, 'M' => 1, _ => 2 };
        return b;
    }
}
