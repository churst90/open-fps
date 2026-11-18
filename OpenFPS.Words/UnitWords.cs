using System.Globalization;

namespace OpenFPS.Common;

/// <summary>Which units a player hears and reads: US (feet, miles, miles an hour, degrees Fahrenheit) or
/// Metric (metres, kilometres, kilometres an hour, degrees Celsius). Every quantity under the hood stays SI.</summary>
public enum UnitSystem
{
    US,
    Metric,
}

/// <summary>
/// The player's units in words: one place for distances, speeds and temperatures, and for reading back what
/// a player types in them. The caller passes the system, so nothing here holds a setting. (Cody, 2026-11-17:
/// US says °F, mph, feet and miles; Metric says °C, km/h, metres and kilometres.)
/// </summary>
public static class UnitWords
{
    /// <summary>A foot in metres.</summary>
    public const float MetresPerFoot = 0.3048f;
    /// <summary>A statute mile in metres.</summary>
    public const float MetresPerMile = 1609.344f;
    /// <summary>A mile an hour in metres a second.</summary>
    public const float MetresPerSecondPerMileAnHour = 0.44704f;
    /// <summary>Kilometres an hour in a metre a second.</summary>
    public const float KilometresAnHourPerMetreASecond = 3.6f;

    /// <summary>
    /// "8 metres", "1 metre", "0.6 metres", "1.2 kilometres"; or "26 feet", "1 foot", "0.2 miles", "1 mile".
    /// Under a kilometre Metric is the words the aids have always said; US keeps whole feet under a tenth of
    /// a mile and one decimal of a mile from there.
    /// </summary>
    public static string Distance(float metres, UnitSystem units)
    {
        if (units == UnitSystem.US)
        {
            if (metres >= MetresPerMile / 10f)
            {
                float miles = MathF.Round(metres / MetresPerMile, 1);
                return miles == 1f ? "1 mile" : $"{Number(miles, "0.0")} miles";
            }
            int feet = Math.Max(1, (int)MathF.Round(metres / MetresPerFoot));
            return feet == 1 ? "1 foot" : $"{feet} feet";
        }

        // Decided on the rounded figure, so 999.6 m is "1 kilometre" and never "1000 metres".
        if (MathF.Round(metres) < 1000f)
        {
            if (metres < 0.95f) return $"{Number(MathF.Max(0.1f, metres), "0.0")} metres";
            int whole = (int)MathF.Round(metres);
            return whole == 1 ? "1 metre" : $"{whole} metres";
        }
        float kilometres = MathF.Round(metres / 1000f, 1);
        return kilometres == 1f ? "1 kilometre" : $"{Number(kilometres, "0.0")} kilometres";
    }

    /// <summary>"30 miles an hour", "1 mile an hour"; or "48 kilometres an hour", "1 kilometre an hour".</summary>
    public static string Speed(float metresPerSecond, UnitSystem units)
    {
        int whole = (int)MathF.Round(units == UnitSystem.US
            ? metresPerSecond / MetresPerSecondPerMileAnHour
            : metresPerSecond * KilometresAnHourPerMetreASecond);
        return units == UnitSystem.US
            ? whole == 1 ? "1 mile an hour" : $"{whole} miles an hour"
            : whole == 1 ? "1 kilometre an hour" : $"{whole} kilometres an hour";
    }

    /// <summary>"75 degrees Fahrenheit"; or "24 degrees Celsius". Whole degrees.</summary>
    public static string Temperature(float celsius, UnitSystem units)
    {
        int whole = (int)MathF.Round(units == UnitSystem.US ? celsius * 9f / 5f + 32f : celsius);
        string scale = units == UnitSystem.US ? "Fahrenheit" : "Celsius";
        return Math.Abs(whole) == 1 ? $"{whole} degree {scale}" : $"{whole} degrees {scale}";
    }

    /// <summary>A distance a player typed in their own units, in metres (US feet, Metric metres).</summary>
    public static float DistanceToMetres(float typed, UnitSystem units)
        => units == UnitSystem.US ? typed * MetresPerFoot : typed;

    /// <summary>A speed a player typed in their own units, in metres a second (US miles an hour, Metric km/h).</summary>
    public static float SpeedToMetresPerSecond(float typed, UnitSystem units)
        => units == UnitSystem.US ? typed * MetresPerSecondPerMileAnHour : typed / KilometresAnHourPerMetreASecond;

    /// <summary>A settings file's word: "us" or "metric" in any case, and the common ways a player might write
    /// either; anything else falls back to US, the default (Cody, 2026-11-17).</summary>
    public static UnitSystem Parse(string? word)
    {
        string s = (word ?? "").Trim().ToLowerInvariant();
        return s.StartsWith("metric", StringComparison.Ordinal)
               || s is "si" or "metres" or "meters" or "kilometres" or "kilometers"
            ? UnitSystem.Metric
            : UnitSystem.US;
    }

    private static string Number(float value, string format) => value.ToString(format, CultureInfo.InvariantCulture);
}
