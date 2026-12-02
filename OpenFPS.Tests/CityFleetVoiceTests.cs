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
/// Changed on purpose 2026-12-02 when the ten liked engine levers went on in the game (changes.md): the fleet moved
/// up to 3 dB, the step van's top up 3.0 and the boxer's bottom down 2.7, the diesel truck 7 % higher in its revs.
/// Waiting on Cody's ear; renders in ~/openfps-listen/levers-on.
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
        ["boxer4_street"] = (78.5f, 86.0f, 83.0f, 3315f),
        ["cummins_compound"] = (106.1f, 103.9f, 94.2f, 2071f),
        ["diesel_i4"] = (78.9f, 84.1f, 83.5f, 1564f),
        ["diesel_truck"] = (93.2f, 94.8f, 90.8f, 1476f),
        ["duramax_compound"] = (107.3f, 106.2f, 93.4f, 1798f),
        ["i4_compact"] = (73.9f, 84.3f, 82.8f, 2539f),
        ["i4_economy"] = (73.0f, 83.8f, 82.7f, 2536f),
        ["i4_midsize"] = (71.4f, 83.1f, 82.6f, 3190f),
        ["i4_sport_street"] = (90.9f, 95.7f, 86.9f, 3920f),
        ["i4_turbo"] = (88.9f, 90.6f, 84.1f, 2991f),
        ["i6_street"] = (72.6f, 83.9f, 83.0f, 2939f),
        ["mail_truck"] = (71.5f, 83.0f, 82.7f, 2338f),
        ["pickup_v8_flowmaster"] = (97.1f, 102.8f, 92.5f, 2754f),
        ["police_interceptor"] = (79.3f, 86.5f, 83.5f, 2706f),
        ["single"] = (101.6f, 107.4f, 98.6f, 5101f),
        ["step_van"] = (88.7f, 91.0f, 89.2f, 1535f),
        ["transit_bus"] = (90.3f, 93.9f, 90.0f, 1986f),
        ["v6"] = (78.5f, 88.0f, 83.6f, 3920f),
        ["v8_mild"] = (97.1f, 101.2f, 91.9f, 2148f),
        ["vtwin_slipon"] = (97.2f, 95.3f, 88.9f, 2649f),
        ["vtwin_stock"] = (78.5f, 81.3f, 80.8f, 2649f),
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
