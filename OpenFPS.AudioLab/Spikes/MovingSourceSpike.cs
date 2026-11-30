using System.Numerics;
using OpenFPS.Sound.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --moving-source [speeds=50,110,300] [miss=7.5,50]: a source driven straight past a still listener,
/// heard three ways at moments set by where the source is now. "now" is how the mixer placed a voice
/// before the emission rule: from the source's present position, its Doppler from the present geometry,
/// no convective gain. "exact" is the emission time solved on the path itself, c(t − τ) = |L − P(τ)|
/// (the earlier root, as BulletFlyby solves it), its pitch dτ/dt taken numerically and its level
/// (1 − M cos θ)^-2 / R at the emission point (Rienstra and Hirschberg, eq. 9.20). "rule" is
/// AudioPhysics.Emission, DopplerFactor and ConvectiveGain from the present position and velocity,
/// as the mixer places a voice now. Bearing is degrees ahead of abeam, level dB against the exact,
/// pitch cents against the exact.
/// </summary>
public static class MovingSourceSpike
{
    public static int Run(string[] args)
    {
        float[] speeds = List(args, "speeds=", new[] { 50f, 110f, 300f });
        float[] misses = List(args, "miss=", new[] { 7.5f, 50f });
        float c = AudioPhysics.SpeedOfSound;
        float[] at = { -100f, -40f, -15f, -5f, 0f, 5f, 15f, 40f, 100f };
        Console.WriteLine($"A source driven past a still listener, c = {c:F1} m/s. x is where the source is now, m.");
        Console.WriteLine("bearing: degrees ahead of abeam; dB and cents against the exact emission-time solution.");
        foreach (float miss in misses)
        foreach (float kmh in speeds)
        {
            float v = kmh / 3.6f;
            var vel = new Vector3(v, 0f, 0f);
            var lis = new Vector3(0f, 0f, -miss);
            Console.WriteLine($"\n=== {kmh:F0} km/h (Mach {v / c:F3}), {miss:F1} m from the path ===");
            Console.WriteLine($"{"x now",7} {"lag ms",7} {"x heard",8} | {"bearing now",11} {"exact",6} {"rule",6} | "
                            + $"{"level now",9} {"rule",6} {"convective",10} | {"pitch now",9} {"rule",6} {"exact ratio",11}");
            foreach (float x in at)
            {
                float t = x / v;
                var now = new Vector3(x, 0f, 0f);
                // The exact emission time on the path x = vτ, independent of the rule.
                float tau = EmissionTime(t, miss, v, c);
                var heard = new Vector3(v * tau, 0f, 0f);
                float h = 1e-3f;
                float ratio = (EmissionTime(t + h, miss, v, c) - EmissionTime(t - h, miss, v, c)) / (2f * h);
                float rExact = Vector3.Distance(lis, heard);
                float gExact = AudioPhysics.ConvectiveGain(lis, heard, vel, c) / rExact;

                var (point, lag) = AudioPhysics.Emission(lis, now, vel, c);
                float rRule = Vector3.Distance(lis, point);
                float gRule = AudioPhysics.ConvectiveGain(lis, point, vel, c) / rRule;
                float gNow = 1f / Vector3.Distance(lis, now);

                float pNow = AudioPhysics.DopplerFactor(lis, Vector3.Zero, now, vel, speedOfSound: c);
                float pRule = AudioPhysics.DopplerFactor(lis, Vector3.Zero, point, vel, speedOfSound: c);

                Console.WriteLine($"{x,7:F0} {lag * 1000f,7:F1} {point.X,8:F1} | {Bearing(lis, now),11:F1} {Bearing(lis, heard),6:F1} "
                                + $"{Bearing(lis, point),6:F1} | {Db(gNow / gExact),9:F2} {Db(gRule / gExact),6:F2} "
                                + $"{Db(AudioPhysics.ConvectiveGain(lis, heard, vel, c)),10:F2} | {Cents(pNow / ratio),9:F1} "
                                + $"{Cents(pRule / ratio),6:F1} {ratio,11:F4}");
            }
        }
        return 0;
    }

    /// <summary>The time a sound arriving at <paramref name="t"/> left a source at (vτ, 0, 0), heard
    /// <paramref name="miss"/> from its path: c²(t − τ)² = b² + v²τ², the earlier root.</summary>
    private static float EmissionTime(float t, float miss, float v, float c)
    {
        double c2 = (double)c * c, v2 = (double)v * v, b2 = (double)miss * miss;
        return (float)((c2 * t - Math.Sqrt(c2 * v2 * t * t + b2 * (c2 - v2))) / (c2 - v2));
    }

    private static float Bearing(Vector3 lis, Vector3 p)
    {
        var d = p - lis;
        return MathF.Atan2(d.X, d.Z) * 180f / MathF.PI;
    }

    private static float Db(float ratio) => 20f * MathF.Log10(MathF.Max(1e-9f, ratio));
    private static float Cents(float ratio) => 1200f * MathF.Log2(MathF.Max(1e-9f, ratio));

    private static float[] List(string[] args, string key, float[] fallback)
    {
        var a = args.FirstOrDefault(x => x.StartsWith(key, StringComparison.Ordinal));
        if (a == null) return fallback;
        return a[key.Length..].Split(',').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
    }
}
