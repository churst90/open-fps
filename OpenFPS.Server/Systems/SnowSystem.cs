using System.Collections.Concurrent;
using OpenFPS.Environment;

namespace OpenFPS.Server.Systems;

/// <summary>
/// The snow lying on each map (SnowPack), advanced every tick in the map's own weather. The broadcast sends it to
/// every client on the map, as it does the road water. See docs/SNOW_AND_TRACTION.md 2.
/// </summary>
public static class SnowSystem
{
    private static readonly ConcurrentDictionary<string, SnowPack> _maps = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, SnowLying> _lying = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Advances one map's snow by <paramref name="dt"/> seconds: snow and rain falling, mm of water an hour,
    /// in air at <paramref name="celsius"/>. Gives back the pack, whose outflow is what reaches the roads and the ground.</summary>
    public static SnowPack Update(string mapId, float snowMmPerHour, float rainMmPerHour, float celsius, float dt)
    {
        var pack = _maps.GetOrAdd(mapId, _ => new SnowPack());
        pack.Step(snowMmPerHour, rainMmPerHour, celsius, dt);
        _lying[mapId] = SnowLying.Of(pack, _lying.TryGetValue(mapId, out var last) ? last : null);
        return pack;
    }

    /// <summary>The snow or ice that is the surface on a map's beds (SnowLying): none before its first tick.</summary>
    public static SnowLying LyingOn(string? mapId)
        => mapId != null && _lying.TryGetValue(mapId, out var l) ? l : SnowLying.None;

    /// <summary>A map's snow, or null before its first tick.</summary>
    public static SnowPack? PackOf(string mapId) => _maps.TryGetValue(mapId, out var p) ? p : null;

    /// <summary>Tests: forgets every map.</summary>
    internal static void Reset() { _maps.Clear(); _lying.Clear(); }
}
