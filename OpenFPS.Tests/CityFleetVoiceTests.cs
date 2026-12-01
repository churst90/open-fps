using System.Collections.Concurrent;
using OpenFPS.Models;
using OpenFPS.Audio.Fmod;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The city's traffic sounds as it did when Cody approved it (2026-10-04, "vehicles sound good"): each
/// vehicle the city runs, pulled away to 50 km/h and held, measured at a metre in three bands against the
/// approved build's own output (cc1855a8), within half a decibel. A change is made on purpose, by ear, with
/// the table. Changed on purpose 2026-10-05 when the engine bays were opened up (EngineBaySpec): the diesel
/// pickup, step van and mail truck moved up to 1.8 dB, waiting on Cody's ear (changes.md, 2026-10-05).
/// At this cruise the commuter cars measure within half a decibel of each other in every band: their
/// engines are 11-20 dB under the one shared tyre (TyreProfile.SportsOnAsphalt).
/// Changed on purpose 2026-11-30, by Cody's ear ("I like the tire frequency now"), when rolling noise took
/// CNOSSOS-EU's octave bands (RollingOctaves): the tyre-led cars moved down 1-3 dB below 2 kHz and up to
/// 0.6 dB above it.
/// </summary>
public class CityFleetVoiceTests
{
    private readonly ITestOutputHelper _o;
    public CityFleetVoiceTests(ITestOutputHelper o) => _o = o;

    private const int Sr = 44100, Block = 512;

    /// <summary>dB SPL at 1 m over the 50 km/h cruise: below 250 Hz, 250 Hz to 2 kHz, above 2 kHz;
    /// and the median rpm there.</summary>
    private static readonly Dictionary<string, (float Low, float Mid, float High, float Rpm)> Approved = new()
    {
        ["boxer4_street"] = (81.2f, 87.9f, 82.9f, 3312f),
        ["cummins_compound"] = (105.5f, 103.2f, 94.5f, 1994f),
        ["diesel_i4"] = (77.6f, 83.6f, 83.2f, 1535f),
        ["diesel_truck"] = (93.7f, 96.0f, 92.0f, 1372f),
        ["duramax_compound"] = (107.6f, 106.5f, 94.1f, 1767f),
        ["i4_compact"] = (73.0f, 83.3f, 82.3f, 2537f),
        ["i4_economy"] = (72.6f, 83.0f, 82.3f, 2535f),
        ["i4_midsize"] = (72.3f, 83.0f, 82.2f, 3187f),
        ["i4_sport_street"] = (91.8f, 97.6f, 87.9f, 3919f),
        ["i4_turbo"] = (89.1f, 91.5f, 85.7f, 2983f),
        ["i6_street"] = (73.8f, 83.7f, 82.6f, 2938f),
        ["mail_truck"] = (73.0f, 82.7f, 82.4f, 2354f),
        ["pickup_v8_flowmaster"] = (95.5f, 102.5f, 93.2f, 2754f),
        ["police_interceptor"] = (77.8f, 86.7f, 83.6f, 2708f),
        ["single"] = (101.2f, 107.1f, 98.9f, 5098f),
        ["step_van"] = (86.9f, 89.5f, 86.2f, 1540f),
        ["transit_bus"] = (90.5f, 94.0f, 90.3f, 1975f),
        ["v6"] = (77.8f, 86.8f, 83.1f, 3918f),
        ["v8_mild"] = (97.6f, 102.1f, 93.5f, 2152f),
        ["vtwin_slipon"] = (95.9f, 95.1f, 89.5f, 2648f),
        ["vtwin_stock"] = (76.5f, 81.0f, 80.5f, 2649f),
    };

    /// <summary>Every road vehicle the city map runs (OpenFPS.Server/maps/city.json "Vehicles").</summary>
    public static readonly string[] CityTraffic =
    {
        "boxer4_street", "cummins_compound", "diesel_i4", "diesel_truck", "duramax_compound", "i4_compact",
        "i4_economy", "i4_midsize", "i4_sport_street", "i4_turbo", "i6_street", "mail_truck",
        "pickup_v8_flowmaster", "police_interceptor", "single", "step_van", "transit_bus", "v6", "v8_mild",
        "vtwin_slipon", "vtwin_stock",
    };

    /// <summary>
    /// The voice the mixer plays (<see cref="EngineVoiceState"/>), pulled away from a standstill at
    /// 2 m/s² to 50 km/h and held there: 4 s still, the ramp, then 6 s of cruise metered.
    /// </summary>
    internal static (float Low, float Mid, float High, float Rpm) Fingerprint(string key)
    {
        var v = MachineRegistry.VehicleFor(key);
        var voice = new EngineVoiceState(v, Sr, 11);
        voice.Revive();
        var buf = new float[Block];
        float dtBlock = Block / (float)Sr, target = 0f, top = 50f / 3.6f;
        int still = (int)(4f / dtBlock), ramp = (int)(top / 2f / dtBlock), cruise = (int)(6f / dtBlock);
        // Two poles at each corner, so a band is a band and not a shelf.
        float aLow = 1f - MathF.Exp(-2f * MathF.PI * 250f / Sr);
        float aHigh = 1f - MathF.Exp(-2f * MathF.PI * 2000f / Sr);
        float l1 = 0, l2 = 0, h1 = 0, h2 = 0;
        double low = 0, mid = 0, high = 0;
        long n = 0;
        var rpms = new List<float>();
        for (int b = 0; b < still + ramp + cruise; b++)
        {
            if (b >= still) target = MathF.Min(top, target + 2f * dtBlock);
            voice.TargetSpeed = target;
            voice.Render(buf);
            bool metered = b >= still + ramp + (int)(1f / dtBlock);   // a second to settle at the cruise
            if (metered) rpms.Add(voice.Engine.Rpm);
            foreach (float x0 in buf)
            {
                float x = x0 * voice.PascalsAtFullScale;
                l1 += aLow * (x - l1); l2 += aLow * (l1 - l2);
                h1 += aHigh * (x - h1); h2 += aHigh * (h1 - h2);
                if (!metered) continue;
                float lo = l2, hi = x - h2, md = x - lo - hi;
                low += (double)lo * lo; mid += (double)md * md; high += (double)hi * hi; n++;
            }
        }
        static float Db(double e, long n) => (float)(10.0 * Math.Log10(Math.Max(1e-30, e / n) / (20e-6 * 20e-6)));
        rpms.Sort();
        return (Db(low, n), Db(mid, n), Db(high, n), rpms[rpms.Count / 2]);
    }

    [Fact]
    public void EveryCityVehicleSoundsAsApproved()
    {
        var got = new ConcurrentDictionary<string, (float Low, float Mid, float High, float Rpm)>();
        Parallel.ForEach(CityTraffic, key => got[key] = Fingerprint(key));

        var bad = new List<string>();
        foreach (var key in CityTraffic)
        {
            var g = got[key];
            _o.WriteLine($"[\"{key}\"] = ({g.Low:F1}f, {g.Mid:F1}f, {g.High:F1}f, {g.Rpm:F0}f),");
            if (!Approved.TryGetValue(key, out var a)) { bad.Add($"{key}: not in the approved table"); continue; }
            if (MathF.Abs(g.Low - a.Low) > 0.5f || MathF.Abs(g.Mid - a.Mid) > 0.5f || MathF.Abs(g.High - a.High) > 0.5f
                || MathF.Abs(g.Rpm - a.Rpm) > a.Rpm * 0.03f)
                bad.Add($"{key}: low/mid/high {g.Low:F1}/{g.Mid:F1}/{g.High:F1} dB at {g.Rpm:F0} rpm, "
                      + $"approved {a.Low:F1}/{a.Mid:F1}/{a.High:F1} dB at {a.Rpm:F0} rpm");
        }
        Assert.True(bad.Count == 0,
            "A city vehicle no longer sounds as Cody approved it. If that was meant, it needs his ear, then this table:\n  "
            + string.Join("\n  ", bad));
    }
}
