using System.Globalization;
using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Physics;
using OpenFPS.Environment;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Systems;
using OpenFPS.Words;

namespace OpenFPS.Server.Core;

/// <summary>
/// /weather: what the weather is, and setting it for testing. The weather is the whole server's, so
/// setting it is a staff command (Permissions).
///
///     /weather                        the weather and the wind now
///     /weather clear|rain|snow|storm  that front, held until /weather auto
///     /weather rain heavy             rain at a rate: light, moderate, heavy, violent, or mm/h
///     /weather wind 8 northwest       the wind, held; a direction and steady/gusty/very gusty optional
///     /weather temperature 25         the air on every map, held, in the player's degrees (25f, -4c too)
///     /weather auto                   back to fronts rolling in on their own
///
/// The answer is one or two short plain sentences: a screen reader reads it.
/// </summary>
public partial class CommandHandler
{
    private static string WeatherUsage(UnitSystem units) =>
        "Usage: /weather, /weather clear, rain, snow or storm, /weather drizzle, /weather rain light, moderate, heavy or extreme, or a rate in "
        + RainUnitWords(units)
        + ", or dBZ, and drops then a size"
        + (units == UnitSystem.US ? " in inches" : "")
        + ", /weather freezing rain, /weather sleet, /weather snow light, moderate or heavy, /weather hail pea, marble, quarter, golf or baseball, /weather wind SPEED [DIRECTION] [steady, gusty or very gusty] "
        + $"(SPEED in {WindUnitWords(units)}), /weather temperature DEGREES ({TemperatureUnitWords(units)}), or /weather auto.";

    private void HandleWeather(UserSession session, string[] args, Action<IMessage> reply)
    {
        var env = _server.WorldEnvironment;
        if (args.Length == 0)
        {
            // The sky over your map, and what is falling now as well as the front: a front that has just
            // cleared leaves its rain falling for a minute or two (Cody, 2026-10-08: rain heard under
            // "Clear").
            var atmosphere = _maps.TryGetMapData(session.CurrentMapId, out var map) ? MapAtmosphere.Of(map) : MapAtmosphere.Default;
            var now = env.GetStateForMap(atmosphere);
            var falling = env.HeldPrecipitation ?? env.PrecipitationFor(now);
            string front = ScenarioWord(env.CurrentScenario);
            if (env.HeldPrecipitation == null)
            {
                if (env.CurrentScenario == WeatherType.Clear && falling.Falling) front = "Clearing";
                else if (env.CurrentScenario != WeatherType.Clear && !falling.Falling) front += " coming in";
            }
            string held = env.Pinned ? " Held until /weather auto." : " It changes on its own.";
            if (falling.Falling) held = " " + DescribePrecipitation(falling, session.Units) + held;
            held = DescribeSnowLying(SnowSystem.PackOf(session.CurrentMapId), now.Temperature, session.Units) + held;
            string turning = atmosphere.HeldWeather == null ? DescribeTurning(now.WindVelocity, env.TargetWind) : "";
            Say(reply, $"{front}. {DescribeWind(now.WindVelocity, now.WindGustiness, session.Units)}{turning} " +
                       $"{UnitWords.Temperature(now.Temperature, session.Units)}.{held}");
            return;
        }

        string first = args[0].ToLowerInvariant();
        if (first == "auto")
        {
            env.Unpin();
            Say(reply, "The weather changes on its own again.");
            return;
        }

        if (TryHandlePrecipitation(first, args, env, session.Units, reply)) return;

        if (Enum.TryParse<WeatherType>(first, ignoreCase: true, out var scenario) && !int.TryParse(first, out _))
        {
            env.PinScenario(scenario);
            _server.BroadcastEnvironment();
            if (env.HeldTemperature is float air && env.HeldPrecipitation is { } falling &&
                ((scenario is WeatherType.Rain or WeatherType.Storm && falling.Kind == PrecipitationKind.Snow) ||
                 (scenario == WeatherType.Snow && falling.Kind == PrecipitationKind.Rain)))
            {
                string why = falling.Kind == PrecipitationKind.Snow ? "cold" : "warm";
                string asked = falling.Kind == PrecipitationKind.Snow ? "rain" : "snow";
                string now = falling.Kind == PrecipitationKind.Snow ? "snow" : "rain";
                Say(reply, $"Too {why} for {asked} at {UnitWords.Temperature(air, session.Units)}: {now} coming in. /weather auto lets the air go.");
                return;
            }
            Say(reply, $"{ScenarioWord(scenario)} coming in. {DescribeWind(env.TargetWind, env.TargetGustiness, session.Units)}");
            return;
        }

        if (first is "temperature" or "temp")
        {
            if (!TryParseTemperature(args.AsSpan(1), session.Units, out float celsius, out string? wrong))
            {
                Say(reply, wrong);
                return;
            }
            var before = env.HeldPrecipitation;
            env.PinTemperature(celsius);
            _server.BroadcastEnvironment();
            string turning = before is { } was && env.HeldPrecipitation is { } now && was.Kind != now.Kind
                ? now.Kind == PrecipitationKind.Snow ? " The rain turns to snow." : " The snow turns to rain."
                : "";
            Say(reply, $"The air is {UnitWords.Temperature(celsius, session.Units)} on every map until /weather auto.{turning}");
            return;
        }

        if (first == "wind")
        {
            if (!TryParseWind(args.AsSpan(1), env, session.Units, out var velocity, out float gustiness, out string? error))
            {
                Say(reply, error ?? WeatherUsage(session.Units));
                return;
            }
            env.PinWind(velocity, gustiness);
            _server.BroadcastEnvironment();
            Say(reply, DescribeWind(velocity, gustiness, session.Units));
            return;
        }

        Say(reply, WeatherUsage(session.Units));
    }

    /// <summary>The least snow said, mm deep: under it the ground's own surface still answers.</summary>
    private const float SnowSaidFromMm = SnowGround.LiesFromMm;

    /// <summary>
    /// " Snow lying 6 centimetres deep, powder; 3 centimetres on the roads." or nothing: how deep, and the snow as it
    /// feels underfoot in air at <paramref name="celsius"/> (docs/SNOW_AND_TRACTION.md 2's table).
    /// </summary>
    internal static string DescribeSnowLying(SnowPack? pack, float celsius, UnitSystem units)
    {
        if (pack == null) return "";
        var open = pack[SnowBed.Open];
        var road = pack[SnowBed.Road];
        if (open.DepthMm < SnowSaidFromMm && road.DepthMm < SnowSaidFromMm) return "";
        string roads = road.DepthMm < SnowSaidFromMm ? "; the roads are clear"
                     : UnitWords.SnowDepth(road.DepthMm, units) == UnitWords.SnowDepth(open.DepthMm, units) ? ", the roads too"
                     : $"; {UnitWords.SnowDepth(road.DepthMm, units)} on the roads";
        return $" Snow lying {UnitWords.SnowDepth(open.DepthMm, units)} deep, {SnowFeel(open, celsius)}{roads}.";
    }

    /// <summary>The snow as the plan's table words it: ice, wet, crusted, powder, fresh or settled. Melt water held
    /// in freezing air is a crust forming, refrozen from the top down.</summary>
    internal static string SnowFeel(SnowColumn c, float celsius)
    {
        float iceDepth = c.IceMm * 1000f / SnowLaw.IceDensity;
        if (iceDepth >= c.DepthMm - iceDepth) return "ice";
        bool holdsWater = c.LiquidMm > 0.01f * c.SnowMm;
        if (holdsWater && celsius >= 0f) return "wet";
        if (holdsWater || c.IceMm > 0f) return "crusted";
        return c.Density < 100f ? "powder" : c.Density < 200f ? "fresh" : "settled";
    }

    private static string ScenarioWord(WeatherType w) => w switch
    {
        WeatherType.Clear => "Clear",
        WeatherType.Rain => "Rain",
        WeatherType.Snow => "Snow",
        WeatherType.Storm => "Storm",
        _ => w.ToString(),
    };

    /// <summary>"Wind 18 miles an hour from the north west, gusty." or "Calm."</summary>
    internal static string DescribeWind(Vector3 velocity, float gustiness, UnitSystem units)
    {
        float speed = new Vector2(velocity.X, velocity.Z).Length();
        if (speed < 0.5f) return "Calm.";
        var air = new WindAir(velocity.X, velocity.Z, 0f, 0, 0, 0);
        return $"Wind {UnitWords.Speed(speed, units)} from the {CompassWord(air.FromDegrees)}, {GustWord(gustiness)}.";
    }

    /// <summary>The coldest and warmest air /weather temperature sets, °C: a hard winter's night to a desert noon.</summary>
    private const float ColdestCelsius = -40f, WarmestCelsius = 50f;

    private static string TemperatureUnitWords(UnitSystem units)
        => units == UnitSystem.US ? "Fahrenheit" : "Celsius";

    /// <summary>
    /// "25", "25f", "-4 c", "25 degrees fahrenheit": a temperature in the player's own degrees unless it says which,
    /// in °C. Fahrenheit and Celsius may be named by their first letter.
    /// </summary>
    internal static bool TryParseTemperature(ReadOnlySpan<string> args, UnitSystem units, out float celsius, out string error)
    {
        celsius = 0f;
        error = "";
        string joined = string.Concat(args.ToArray()).ToLowerInvariant().Replace("°", "").Replace("degrees", "").Replace("degree", "");
        bool? fahrenheit = null;
        foreach (var (word, isF) in new[] { ("fahrenheit", true), ("celsius", false), ("f", true), ("c", false) })
            if (joined.EndsWith(word, StringComparison.Ordinal)) { fahrenheit = isF; joined = joined[..^word.Length]; break; }
        fahrenheit ??= units == UnitSystem.US;
        if (!float.TryParse(joined, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed) || !float.IsFinite(typed))
        {
            error = $"Say the temperature in degrees {TemperatureUnitWords(units)}, like /weather temperature {(units == UnitSystem.US ? "25" : "-4")}.";
            return false;
        }
        celsius = fahrenheit.Value ? (typed - 32f) * 5f / 9f : typed;
        if (celsius < ColdestCelsius || celsius > WarmestCelsius)
        {
            var said = fahrenheit.Value ? UnitSystem.US : UnitSystem.Metric;
            error = $"The air I will set is from {UnitWords.Temperature(ColdestCelsius, said)} to {UnitWords.Temperature(WarmestCelsius, said)}.";
            return false;
        }
        return true;
    }

    private static string WindUnitWords(UnitSystem units)
        => units == UnitSystem.US ? "miles an hour" : "kilometres an hour";

    /// <summary>
    /// " Turning to come from the west." when the wind is on its way round to a direction more than half a point of
    /// the compass off where it blows from now (a front arriving, or the day's turn when it has far to go), else
    /// nothing: the wind changes direction only with the weather, so the weather says where it is going.
    /// </summary>
    internal static string DescribeTurning(Vector3 now, Vector3 target)
    {
        if (new Vector2(now.X, now.Z).Length() < 0.5f || new Vector2(target.X, target.Z).Length() < 0.5f) return "";
        float from = new WindAir(now.X, now.Z, 0f, 0, 0, 0).FromDegrees, to = new WindAir(target.X, target.Z, 0f, 0, 0, 0).FromDegrees;
        float apart = MathF.Abs(((to - from) % 360f + 540f) % 360f - 180f);
        return apart > 22.5f && CompassWord(to) != CompassWord(from) ? $" Turning to come from the {CompassWord(to)}." : "";
    }

    internal static string GustWord(float gustiness) => gustiness < 0.2f ? "steady" : gustiness < 0.5f ? "gusty" : "very gusty";

    /// <summary>The nearest of the eight points to a bearing; exactly between two, the cardinal.</summary>
    internal static string CompassWord(float degrees)
    {
        // Wrapped in float, as it always was: the wrap rounds a bearing a float's width off a midpoint onto it.
        return CompassWords.Of(((degrees % 360f) + 360f) % 360f, 8);
    }

    /// <summary>Each of the sixteen points run together ("northnortheast") and by its initials ("nne"),
    /// to its bearing.</summary>
    internal static readonly Dictionary<string, float> Bearings = BearingsOf();

    private static Dictionary<string, float> BearingsOf()
    {
        var bearings = new Dictionary<string, float>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < CompassWords.Sixteen.Length; i++)
        {
            string[] words = CompassWords.Sixteen[i].Split(' ');
            bearings[string.Concat(words)] = i * 22.5f;
            bearings[string.Concat(words.Select(w => w[0]))] = i * 22.5f;
        }
        return bearings;
    }

    /// <summary>
    /// "8", "8 northwest", "8 north west gusty", "12 270 very gusty", "0": a speed in the player's units
    /// (miles an hour or kilometres an hour), where it blows from (a compass point or degrees; the present
    /// direction if not said), and how gusty (as it is if not said). "calm" alone is no wind.
    /// </summary>
    internal static bool TryParseWind(ReadOnlySpan<string> args, WorldEnvironmentSystem env, UnitSystem units,
                                      out Vector3 velocity, out float gustiness, out string? error)
    {
        velocity = default; error = null;
        gustiness = env.TargetGustiness;
        var words = new List<string>();
        foreach (var a in args) words.Add(a.ToLowerInvariant().Replace(",", ""));
        if (words.Count == 0) { error = WeatherUsage(units); return false; }

        float speed;
        if (words[0] == "calm") { speed = 0f; words.RemoveAt(0); }
        else if (TryParseSpeed(words[0], units, out float typed) && float.IsFinite(typed) && typed >= 0f)
        {
            speed = typed;
            words.RemoveAt(0);
        }
        else
        {
            error = $"{args[0]} is not a wind speed. Say it in {WindUnitWords(units)}, from 0 to {UnitWords.Speed(40f, units)}.";
            return false;
        }
        if (speed > 40f) { error = $"The strongest wind I will set is {UnitWords.Speed(40f, units)}."; return false; }

        // How gusty: the last word or two.
        if (words.Count >= 2 && words[^2] == "very" && words[^1] == "gusty") { gustiness = 0.8f; words.RemoveRange(words.Count - 2, 2); }
        else if (words.Count >= 1 && words[^1] is "verygusty" or "stormy") { gustiness = 0.8f; words.RemoveAt(words.Count - 1); }
        else if (words.Count >= 1 && words[^1] == "gusty") { gustiness = 0.4f; words.RemoveAt(words.Count - 1); }
        else if (words.Count >= 1 && words[^1] == "steady") { gustiness = 0.1f; words.RemoveAt(words.Count - 1); }

        // Where from: the rest, run together ("north west" is "northwest"), or degrees.
        float from;
        words.RemoveAll(w => w is "from" or "the");
        string joined = string.Concat(words), where = joined.Replace("-", "");
        if (where.Length == 0)
        {
            var target = env.TargetWind;
            from = new Vector2(target.X, target.Z).Length() > 0.01f
                ? new WindAir(target.X, target.Z, 0f, 0, 0, 0).FromDegrees
                : 270f;
        }
        else if (Bearings.TryGetValue(where, out float b)) from = b;
        else if (float.TryParse(joined, NumberStyles.Float, CultureInfo.InvariantCulture, out float deg) && float.IsFinite(deg))
            from = ((deg % 360f) + 360f) % 360f;
        else { error = $"I do not know the direction {string.Join(" ", words)}. Say a compass point, like north west, or degrees."; return false; }

        var air = WindAir.FromCompass(speed, from, 0f);
        velocity = new Vector3(air.East, 0f, air.North);
        return true;
    }

    /// <summary>The number a player typed, in metres a second: their own unit's suffix allowed after it ("20mph",
    /// "30km/h"), and "m/s" in either system, as /weather wind has always read it.</summary>
    private static bool TryParseSpeed(string word, UnitSystem units, out float metresPerSecond)
    {
        bool si = word.EndsWith("m/s", StringComparison.Ordinal);
        string suffix = si ? "m/s" : units == UnitSystem.US ? "mph" : "km/h";
        if (word.EndsWith(suffix, StringComparison.Ordinal)) word = word[..^suffix.Length];
        bool read = float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out float typed);
        metresPerSecond = si ? typed : UnitWords.SpeedToMetresPerSecond(typed, units);
        return read;
    }
}
