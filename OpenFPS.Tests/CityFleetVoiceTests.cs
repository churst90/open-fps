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
/// Changed on purpose 2026-12-02 when wall heat went on (Woschni, LabLevers.WallHeat): the small diesel's and the step van's cruise moved from
/// about 1,550 to 1,950 rpm, the rest within 2 dB. Both approved by Cody's ear ("2k rpm sounds fine").
/// Changed on purpose 2026-12-03 when the turbine's measured pass and the muffler's loss law went on in the game
/// (docs/EXHAUST_CARDS.md sections 32 and 33), by Cody's ear on the cars and trucks: the fleet rose up to 13.5 dB
/// in the low band, the pickup and the V-twin most, and the turbo four and the W16 4 to 9 dB.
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
        ["boxer4_street"] = (86.2f, 92.3f, 84.8f, 3319f),
        ["cummins_compound"] = (110.3f, 107.9f, 94.3f, 2080f),
        ["diesel_i4"] = (82.9f, 85.2f, 83.7f, 1976f),
        ["diesel_truck"] = (101.8f, 98.1f, 91.3f, 1527f),
        ["duramax_compound"] = (112.6f, 111.8f, 96.8f, 1801f),
        ["i4_compact"] = (82.1f, 87.3f, 83.4f, 2541f),
        ["i4_economy"] = (80.6f, 85.8f, 82.9f, 2540f),
        ["i4_midsize"] = (77.4f, 85.4f, 83.0f, 3196f),
        ["i4_sport_street"] = (95.4f, 99.8f, 91.0f, 3922f),
        ["i4_turbo"] = (98.4f, 99.2f, 87.7f, 2994f),
        ["i6_street"] = (78.4f, 89.5f, 84.9f, 2941f),
        ["mail_truck"] = (80.2f, 83.8f, 82.9f, 2345f),
        ["pickup_v8_flowmaster"] = (111.8f, 109.1f, 96.5f, 2756f),
        ["police_interceptor"] = (81.6f, 88.8f, 84.4f, 2707f),
        ["single"] = (108.3f, 115.0f, 105.2f, 5104f),
        ["step_van"] = (91.7f, 92.4f, 90.2f, 1942f),
        ["transit_bus"] = (92.9f, 96.6f, 94.7f, 1989f),
        ["v6"] = (83.6f, 93.1f, 87.0f, 3921f),
        ["v8_mild"] = (100.2f, 105.1f, 95.9f, 2149f),
        ["vtwin_slipon"] = (110.5f, 108.0f, 96.5f, 2650f),
        ["vtwin_stock"] = (95.1f, 87.9f, 82.3f, 2650f),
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
