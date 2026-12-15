namespace OpenFPS.Server.Core;

/// <summary>
/// Which maps are stepped: only those somebody is on (Cody, 2026-12-14: "maps with no one on them probably
/// shouldn't even get updates"). A map nobody is on stops where it is and goes on from there when somebody
/// arrives. Its own clock stops with it, so the timers its people and cars keep (a phone call due, a remark,
/// a walker's fright) are not all due at once on waking. Only its weather goes on, a second at a time: the
/// roads are wet when somebody arrives after the rain.
/// </summary>
public sealed class MapSleep
{
    /// <summary>How much of the weather a sleeping map takes at a time, seconds.</summary>
    public const float WeatherStepSeconds = 1f;

    /// <summary>How long every map is stepped at start, seconds of the server's clock, whoever is on it. Its one-off
    /// work waits for its buildings to be placed: the places to pull in beside a door are found two seconds in,
    /// a third of a second of work on the city that otherwise fell on the first arrival.</summary>
    public const double SettleSeconds = 5.0;

    private sealed class State
    {
        public bool Stepped;
        public double FirstStepped;
        public bool Asleep;
        public double AsleepAt;
        public double Slept;
        public float WeatherOwed;
    }

    private readonly Dictionary<string, State> _maps = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a map is stepped this tick, at <paramref name="now"/> on the server's clock. A map is stepped for its
    /// first <see cref="SettleSeconds"/> whoever is on it, so its one-off work (drivers, parking places, the
    /// walkers' minds) is done at start and not on the first arrival.
    /// </summary>
    public bool Step(string mapId, bool occupied, double now)
    {
        if (!_maps.TryGetValue(mapId, out var s)) _maps[mapId] = s = new State();
        if (!s.Stepped)
        {
            s.Stepped = true;
            s.FirstStepped = now;
        }
        if (occupied || now - s.FirstStepped < SettleSeconds)
        {
            if (s.Asleep)
            {
                s.Slept += now - s.AsleepAt;
                s.Asleep = false;
                s.WeatherOwed = 0f;
            }
            return true;
        }
        if (!s.Asleep)
        {
            s.Asleep = true;
            s.AsleepAt = now;
        }
        return false;
    }

    /// <summary>Whether a map is asleep now.</summary>
    public bool IsAsleep(string mapId) => _maps.TryGetValue(mapId, out var s) && s.Asleep;

    /// <summary>How long a map has been asleep, seconds, or 0 when it is awake.</summary>
    public double AsleepFor(string mapId, double now) => _maps.TryGetValue(mapId, out var s) && s.Asleep ? now - s.AsleepAt : 0;

    /// <summary>A map's own clock: the server's, less the time it has slept, and stopped while it sleeps.</summary>
    public double Now(string mapId, double now)
    {
        if (!_maps.TryGetValue(mapId, out var s)) return now;
        return (s.Asleep ? s.AsleepAt : now) - s.Slept;
    }

    /// <summary>A sleeping map's weather owed after another <paramref name="dt"/>: the time to step it by when a
    /// whole step is due, else 0.</summary>
    public float Weather(string mapId, float dt)
    {
        if (!_maps.TryGetValue(mapId, out var s)) return 0f;
        s.WeatherOwed += dt;
        if (s.WeatherOwed < WeatherStepSeconds) return 0f;
        float owed = s.WeatherOwed;
        s.WeatherOwed = 0f;
        return owed;
    }
}
