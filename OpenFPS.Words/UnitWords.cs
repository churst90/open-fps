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
/// The player's units in words: one place for distances, speeds, temperatures and rainfall, and for reading
/// back what a player types in them. The caller passes the system, so nothing here holds a setting. (Cody,
/// 2026-11-17: US says °F, mph, feet and miles; Metric says °C, km/h, metres and kilometres. 2026-11-18:
/// rainfall mirrors them, in inches under US.)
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
    /// <summary>A millimetre in inches: 25.4 to the inch. The rain rate and the drop size share it.</summary>
    public const float MillimetresPerInch = 25.4f;

    /// <summary>
    /// "8 metres", "1 metre", "0.6 metres", "1.2 kilometres"; or "26 feet", "1 foot", "0.2 miles", "1 mile".
    /// Under a kilometre Metric is the words the aids have always said; US keeps whole feet under a tenth of
    /// a mile and one decimal of a mile from there.
    /// </summary>
    public static string Distance(float metres, UnitSystem units) => Distance(metres, units, -1);

    /// <summary>
    /// A distance at the precision a sentence has always used in Metric: <paramref name="decimals"/> 0 for
    /// "5 metres", 1 for "5.5 metres" (always plural, as the sentences say it), and -1 for the aids' own
    /// rounded words. US ignores it: whole feet under a tenth of a mile, then one decimal of a mile. Metric
    /// at a thousand metres or more is always kilometres (stage 1's rule).
    /// </summary>
    public static string Distance(float metres, UnitSystem units, int decimals, bool singular = false)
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
            if (decimals < 0)
            {
                if (metres < 0.95f) return $"{Number(MathF.Max(0.1f, metres), "0.0")} metres";
                int whole = (int)MathF.Round(metres);
                return whole == 1 ? "1 metre" : $"{whole} metres";
            }
            string number = Number(metres, decimals == 0 ? "0" : "0." + new string('0', decimals));
            bool one = singular && MathF.Round(metres) == 1f;
            return $"{number} {(one ? "metre" : "metres")}";
        }
        float kilometres = MathF.Round(metres / 1000f, 1);
        return kilometres == 1f ? "1 kilometre" : $"{Number(kilometres, "0.0")} kilometres";
    }

    /// <summary>
    /// A length under a metre in the words a marksman uses: Metric centimetres to the nearest five, as the
    /// spotter has always called them, and US whole inches (at least one).
    /// </summary>
    public static string ShortDistance(float metres, UnitSystem units)
    {
        float a = MathF.Abs(metres);
        if (units == UnitSystem.US)
        {
            int inches = Math.Max(1, (int)MathF.Round(a / 0.0254f));
            return inches == 1 ? "1 inch" : $"{inches} inches";
        }
        int centimetres = (int)MathF.Round(a * 100f / 5f) * 5;
        return $"{centimetres} centimetres";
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

    /// <summary>"25 millimetres an hour", "0.3 millimetres an hour"; or "0.98 inches an hour". Metric keeps the
    /// weather's one decimal; US says a rate in inches, to the hundredth where it needs one.</summary>
    public static string RainRate(float millimetresPerHour, UnitSystem units)
    {
        if (units != UnitSystem.US) return $"{Number(millimetresPerHour, "0.#")} millimetres an hour";
        string inches = Inches(millimetresPerHour / MillimetresPerInch, "0.##");
        return inches == "1" ? "1 inch an hour" : $"{inches} inches an hour";
    }

    /// <summary>"4 millimetres of water an hour"; or "0.16 inches of water an hour": a snow rate as water.</summary>
    public static string WaterRate(float millimetresPerHour, UnitSystem units)
    {
        if (units != UnitSystem.US) return $"{Number(millimetresPerHour, "0.#")} millimetres of water an hour";
        string inches = Inches(millimetresPerHour / MillimetresPerInch, "0.##");
        return inches == "1" ? "1 inch of water an hour" : $"{inches} inches of water an hour";
    }

    /// <summary>"6 centimetres", "1 centimetre"; or "2.5 inches", "1 inch": snow lying, Metric to the whole
    /// centimetre and US to the half inch, at least the one.</summary>
    public static string SnowDepth(float millimetres, UnitSystem units)
    {
        if (units == UnitSystem.US)
        {
            float halves = MathF.Max(2f, MathF.Round(millimetres / MillimetresPerInch * 2f));
            string inches = Number(halves / 2f, "0.#");
            return inches == "1" ? "1 inch" : $"{inches} inches";
        }
        int centimetres = Math.Max(1, (int)MathF.Round(millimetres / 10f));
        return centimetres == 1 ? "1 centimetre" : $"{centimetres} centimetres";
    }

    /// <summary>"1.8 millimetres", "0.3 millimetres"; or a US drop size to the hundredth, "0.08 inches".</summary>
    public static string DropSize(float millimetres, UnitSystem units)
        => units == UnitSystem.US
            ? $"{Inches(millimetres / MillimetresPerInch, "0.00")} inches"
            : $"{Number(millimetres, "0.#")} millimetres";

    /// <summary>"75 degrees Fahrenheit"; or "24 degrees Celsius". Whole degrees.</summary>
    public static string Temperature(float celsius, UnitSystem units)
    {
        int whole = (int)MathF.Round(units == UnitSystem.US ? celsius * 9f / 5f + 32f : celsius);
        string scale = units == UnitSystem.US ? "Fahrenheit" : "Celsius";
        return Math.Abs(whole) == 1 ? $"{whole} degree {scale}" : $"{whole} degrees {scale}";
    }

    /// <summary>Litres in a US quart (US liquid quart, NIST Handbook 44).</summary>
    public const float LitresPerQuart = 0.946353f;

    /// <summary>"1.5 litres"; or "1.6 quarts". To a tenth.</summary>
    public static string Volume(float litres, UnitSystem units)
    {
        string n = Number(units == UnitSystem.US ? litres / LitresPerQuart : litres, "0.#");
        string unit = units == UnitSystem.US ? "quart" : "litre";
        return n == "1" ? $"1 {unit}" : $"{n} {unit}s";
    }

    /// <summary>A volume a player typed in their own units, in litres (US quarts, Metric litres).</summary>
    public static float VolumeToLitres(float typed, UnitSystem units)
        => units == UnitSystem.US ? typed * LitresPerQuart : typed;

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

    /// <summary>Inches in the given format, or to two figures where that rounds a real amount to nothing: a
    /// drizzle is "0.0039 inches an hour", not "0 inches an hour".</summary>
    private static string Inches(float inches, string format)
    {
        string said = Number(inches, format);
        if (inches <= 0f || float.Parse(said, CultureInfo.InvariantCulture) != 0f) return said;
        int places = 1 - (int)MathF.Floor(MathF.Log10(inches));
        return Number(inches, "0." + new string('#', places));
    }
}
