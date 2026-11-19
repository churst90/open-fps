using System.Globalization;
using OpenFPS.Common;
using OpenFPS.Environment;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Systems;

namespace OpenFPS.Server.Core;

/// <summary>
/// /weather for what falls, as a forecaster or a radar would say it:
///
///     /weather drizzle
///     /weather rain light|moderate|heavy|extreme     (or drizzle; violent is extreme)
///     /weather rain 12                               millimetres an hour (inches under US)
///     /weather rain 45 dBZ                           what the radar shows; the rate by Z = 300 R^1.4
///     /weather rain heavy drops 3 mm                 the median drop, separately from the rate
///     /weather freezing rain [same as rain]
///     /weather sleet [light|moderate|heavy|rate]
///     /weather snow light|moderate|heavy|rate        (water equivalent, mm/h)
///     /weather hail pea|marble|quarter|golf|baseball|N mm   with the heavy rain it falls in
///
/// Plain /weather rain, snow and storm are the fronts. The answer is one short sentence, with the
/// colour it would be on the radar.
/// </summary>
public partial class CommandHandler
{
    private static string PrecipitationUsage(UnitSystem units) =>
        $"Say light, moderate, heavy or extreme, a rate in {RainUnitWords(units)}, or dBZ, and drops then a size in {DropUnitWords(units)}.";

    private static string RainUnitWords(UnitSystem units) => units == UnitSystem.US ? "inches an hour" : "millimetres an hour";
    private static string DropUnitWords(UnitSystem units) => units == UnitSystem.US ? "inches" : "millimetres";

    /// <summary>Handles the forms above; false when the words are not one of them.</summary>
    private bool TryHandlePrecipitation(string first, string[] args, WorldEnvironmentSystem env, UnitSystem units, Action<IMessage> reply)
    {
        PrecipitationKind kind;
        int from = 1;
        switch (first)
        {
            case "drizzle":
                kind = PrecipitationKind.Rain; from = 0; break;
            case "rain" when args.Length > 1:
                kind = PrecipitationKind.Rain; break;
            case "freezing":
            case "freezingrain":
                kind = PrecipitationKind.FreezingRain;
                if (args.Length > 1 && args[1].Equals("rain", StringComparison.OrdinalIgnoreCase)) from = 2;
                break;
            case "sleet":
                kind = PrecipitationKind.Sleet; break;
            case "snow" when args.Length > 1:
                kind = PrecipitationKind.Snow; break;
            case "hail":
                kind = PrecipitationKind.Hail; break;
            default:
                return false;
        }

        if (!TryReadPrecipitation(kind, args.AsSpan(from), out var p, out string? error, units))
        {
            Say(reply, error ?? PrecipitationUsage(units));
            return true;
        }
        env.PinPrecipitation(p);
        _server.BroadcastEnvironment();
        Say(reply, DescribePrecipitation(env.HeldPrecipitation ?? p, units));
        return true;
    }

    /// <summary>Reads a rate, a class, a reflectivity, a drop size or a hailstone from the words. A US player's
    /// bare number is inches an hour or inches; an explicit "mm/h" or "mm" is millimetres in either system.</summary>
    public static bool TryReadPrecipitation(PrecipitationKind kind, ReadOnlySpan<string> args, out Precipitation p, out string? error, UnitSystem units = UnitSystem.Metric)
    {
        error = null;
        float rate = kind switch
        {
            PrecipitationKind.Snow => SnowModerate,
            PrecipitationKind.Sleet => SleetModerate,
            PrecipitationKind.Hail => Hydrometeors.HailRainRate,
            _ => Rainfall.ModerateRate,
        };
        float median = 0f, hail = kind == PrecipitationKind.Hail ? 13f : 0f;
        float? dbz = null;
        var words = new System.Collections.Generic.List<string>();
        foreach (var a in args) words.Add(a.ToLowerInvariant().Replace(",", ""));
        for (int i = 0; i < words.Count; i++)
        {
            string w = words[i];
            if (w is "drizzle" && kind is PrecipitationKind.Rain or PrecipitationKind.FreezingRain)
            {
                Hydrometeors.TryParseRainClass(w, out rate, out median);
                continue;
            }
            if (w is "drop" or "drops" or "size")
            {
                if (i + 1 >= words.Count || !TryMeasure(words, i + 1, rate: false, units, out float drop, out var dropUnit, out int dropLast))
                { error = DropRangeError(units); p = default; return false; }
                float millimetres = Millimetres(drop, dropUnit, units);
                if (millimetres < 0.1f || millimetres > 5f) { error = DropRangeError(units); p = default; return false; }
                median = millimetres;
                i = dropLast;
                continue;
            }
            if (kind == PrecipitationKind.Hail && TryReadHail(words, i, units, out float stone, out int stoneLast))
            {
                hail = stone;
                i = stoneLast;
                continue;
            }
            float snow = 0f;
            if ((kind == PrecipitationKind.Snow && TrySnowClass(w, out snow))
                || (kind == PrecipitationKind.Sleet && TrySnowClass(w, out snow, sleet: true)))
            {
                rate = snow;
                continue;
            }
            if (kind is PrecipitationKind.Rain or PrecipitationKind.FreezingRain && Hydrometeors.TryParseRainClass(w, out float r, out float m))
            {
                rate = r; median = m;
                continue;
            }
            bool saysDbz = w.EndsWith("dbz", StringComparison.Ordinal) || (i + 1 < words.Count && words[i + 1] == "dbz");
            if (saysDbz)
            {
                if (TryNumber(w.Replace("dbz", ""), out float reflectivity))
                {
                    if (reflectivity < 5f || reflectivity > 70f) { error = "Say a reflectivity from 5 to 70 dBZ."; p = default; return false; }
                    dbz = reflectivity;
                    if (!w.EndsWith("dbz", StringComparison.Ordinal)) i++;
                    continue;
                }
            }
            if (!saysDbz && TryMeasure(words, i, rate: true, units, out float typed, out var typedUnit, out int typedLast))
            {
                float millimetresAnHour = Millimetres(typed, typedUnit, units);
                if (millimetresAnHour <= 0f || millimetresAnHour > Rainfall.FullIntensityRate)
                { error = RateRangeError(units); p = default; return false; }
                rate = millimetresAnHour;
                i = typedLast;
                continue;
            }
            error = $"I do not know {w}. {PrecipitationUsage(units)}";
            p = default; return false;
        }
        if (dbz is float z)
        {
            // The rate by the WSR-88D's relation, and drops the size that reflect that much at that
            // rate, unless a size was given too.
            rate = Math.Min(Rainfall.FullIntensityRate, Hydrometeors.RateFromDbz(z));
            if (median <= 0f) median = Hydrometeors.MedianForDbz(kind, rate, z);
        }
        p = new Precipitation(kind, rate, median, hail);
        return true;
    }

    private enum MeasureUnit { Default, Millimetres, Inches }

    /// <summary>A typed number with its unit attached ("5mm/h", "0.08in") or as the next word, and the last
    /// word it used. A bare number is millimetres under Metric and inches under US.</summary>
    private static bool TryMeasure(List<string> words, int at, bool rate, UnitSystem units,
                                   out float number, out MeasureUnit unit, out int last)
    {
        last = at;
        if (!TryNumberWithUnit(words[at], rate, units, out number, out unit)) return false;
        if (unit == MeasureUnit.Default && at + 1 < words.Count && TryUnitWord(words[at + 1], rate, units, out var said))
        {
            unit = said;
            last = at + 1;
        }
        return true;
    }

    private static bool TryNumberWithUnit(string token, bool rate, UnitSystem units, out float number, out MeasureUnit unit)
    {
        unit = MeasureUnit.Default;
        string t = token;
        if (t.EndsWith("mm/h", StringComparison.Ordinal)) { t = t[..^4]; unit = MeasureUnit.Millimetres; }
        else if (t.EndsWith("mm", StringComparison.Ordinal)) { t = t[..^2]; unit = MeasureUnit.Millimetres; }
        else if (units == UnitSystem.US && t.EndsWith("in/h", StringComparison.Ordinal)) { t = t[..^4]; unit = MeasureUnit.Inches; }
        else if (units == UnitSystem.US && t.EndsWith("in", StringComparison.Ordinal)) { t = t[..^2]; unit = MeasureUnit.Inches; }
        return TryNumber(t, out number);
    }

    private static bool TryUnitWord(string word, bool rate, UnitSystem units, out MeasureUnit unit)
    {
        unit = MeasureUnit.Default;
        if (word is "mm" or "millimetres" || (rate && word == "mm/h") || (!rate && word == "millimeters"))
        { unit = MeasureUnit.Millimetres; return true; }
        if (units == UnitSystem.US && (word is "in" or "inch" or "inches" || (rate && word == "in/h")))
        { unit = MeasureUnit.Inches; return true; }
        return false;
    }

    private static float Millimetres(float number, MeasureUnit unit, UnitSystem units)
        => unit == MeasureUnit.Inches || (unit == MeasureUnit.Default && units == UnitSystem.US)
            ? number * UnitWords.MillimetresPerInch
            : number;

    /// <summary>A hailstone by name, or a number in the player's units (an explicit millimetre or inch always
    /// that unit), and the last word it used.</summary>
    private static bool TryReadHail(List<string> words, int at, UnitSystem units, out float millimetres, out int last)
    {
        millimetres = 0f;
        last = at;
        if (TryNumberWithUnit(words[at], rate: false, units, out float number, out var unit))
        {
            if (unit == MeasureUnit.Default && at + 1 < words.Count && TryUnitWord(words[at + 1], rate: false, units, out var said))
            {
                unit = said;
                last = at + 1;
            }
            millimetres = Millimetres(number, unit, units);
            if (millimetres < 5f || millimetres > 150f) return false;
        }
        else if (!Hydrometeors.TryParseHail(words[at], out millimetres)) return false;
        if (last + 1 < words.Count && words[last + 1] is "ball" or "size" or "sized") last++;
        return true;
    }

    private static string RateRangeError(UnitSystem units)
        => $"Say a rate up to {UnitWords.RainRate(Rainfall.FullIntensityRate, units)}.";

    private static string DropRangeError(UnitSystem units)
    {
        if (units != UnitSystem.US) return "Say drops then a median size from 0.1 to 5 millimetres.";
        string low = (0.1f / UnitWords.MillimetresPerInch).ToString("0.###", CultureInfo.InvariantCulture);
        string high = (5f / UnitWords.MillimetresPerInch).ToString("0.###", CultureInfo.InvariantCulture);
        return $"Say drops then a median size from {low} to {high} inches.";
    }

    /// <summary>Snow rates as water, mm/h: light under 1 mm of water an hour, heavy over 2.5 (NWS
    /// snowfall intensity, about 1 cm of snow an hour per millimetre of water).</summary>
    private const float SnowLight = 0.5f, SnowModerate = 1.5f, SnowHeavy = 4f;
    private const float SleetLight = 1f, SleetModerate = 3f, SleetHeavy = 8f;

    private static bool TrySnowClass(string w, out float rate, bool sleet = false)
    {
        rate = w switch
        {
            "light" => sleet ? SleetLight : SnowLight,
            "moderate" => sleet ? SleetModerate : SnowModerate,
            "heavy" => sleet ? SleetHeavy : SnowHeavy,
            _ => 0f,
        };
        return rate > 0f;
    }

    private static bool TryNumber(string s, out float n)
        => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out n) && float.IsFinite(n);

    /// <summary>"Rain, heavy, 25 millimetres an hour, drops 1.8 millimetres, orange on the radar."; or, under
    /// US, "Rain, heavy, 0.98 inches an hour, drops 0.07 inches, orange on the radar."</summary>
    public static string DescribePrecipitation(Precipitation p, UnitSystem units = UnitSystem.Metric)
    {
        var spectrum = new ParticleSpectrum();
        var rain = p with { Kind = p.Kind == PrecipitationKind.Hail ? PrecipitationKind.Rain : p.Kind };
        spectrum.Build(rain);
        // A drop size given: the radar sees that spectrum. None given: the rate as a radar reads it, by
        // the WSR-88D's Z-R (Hydrometeors.DbzFromRate), which is how the colour scale is read off the rain.
        float dbz = p.MedianDropMm > 0f || p.Kind is PrecipitationKind.Snow or PrecipitationKind.Sleet
            ? spectrum.Dbz : Hydrometeors.DbzFromRate(p.RateMmPerHour);
        string rate = UnitWords.RainRate(p.RateMmPerHour, units);
        string drops = UnitWords.DropSize(p.EffectiveMedianMm, units);
        string colour = Hydrometeors.RadarColour(dbz, p.Kind);
        switch (p.Kind)
        {
            case PrecipitationKind.Snow:
                return $"Snow, {UnitWords.WaterRate(p.RateMmPerHour, units)}, {colour} on the radar.";
            case PrecipitationKind.Sleet:
                return $"Sleet, {rate}, ice pellets {drops}.";
            case PrecipitationKind.Hail:
                var stones = new ParticleSpectrum();
                stones.Build(p);
                float total = 10f * MathF.Log10(MathF.Pow(10f, dbz / 10f) + MathF.Pow(10f, stones.Dbz / 10f));
                string stone = units == UnitSystem.US
                    ? UnitWords.DropSize(p.HailMm, units)
                    : p.HailMm.ToString("0", CultureInfo.InvariantCulture) + " millimetres";
                return $"Hail, {stone}, with heavy rain, {Hydrometeors.RadarColour(total, p.Kind)} on the radar.";
        }
        string word = p.EffectiveMedianMm < 0.5f && p.RateMmPerHour < 1f ? "drizzle" : Rainfall.Word(Rainfall.Category(p.RateMmPerHour));
        string what = p.Kind == PrecipitationKind.FreezingRain ? "Freezing rain" : "Rain";
        if (word == "drizzle") what = p.Kind == PrecipitationKind.FreezingRain ? "Freezing drizzle" : "Drizzle";
        else what += ", " + (word == "violent" ? "extreme" : word);
        return $"{what}, {rate}, drops {drops}, {colour} on the radar.";
    }
}
