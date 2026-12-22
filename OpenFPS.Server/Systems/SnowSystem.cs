using System.Collections.Concurrent;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Environment;
using OpenFPS.Models;

namespace OpenFPS.Server.Systems;

/// <summary>
/// The snow lying on each map (SnowPack), advanced every tick in the map's own weather. The broadcast sends it to
/// every client on the map, as it does the road water. What wheels and feet press into it (SnowTracks) is kept here
/// for the server's tyres and by each client from what it sees, so it is not sent. See docs/SNOW_AND_TRACTION.md 2.
/// </summary>
public static class SnowSystem
{
    private static readonly ConcurrentDictionary<string, SnowPack> _maps = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, SnowTracks> _tracks = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, SnowLying> _lying = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Advances one map's snow by <paramref name="dt"/> seconds: snow and rain falling, mm of water an hour,
    /// in air at <paramref name="celsius"/>. Gives back the pack, whose outflow is what reaches the roads and the ground.</summary>
    public static SnowPack Update(string mapId, float snowMmPerHour, float rainMmPerHour, float celsius, float dt)
    {
        var pack = _maps.GetOrAdd(mapId, _ => new SnowPack());
        pack.Step(snowMmPerHour, rainMmPerHour, celsius, dt);
        var tracks = _tracks.GetOrAdd(mapId, _ => new SnowTracks());
        tracks.Step(pack[SnowBed.Open], pack[SnowBed.Road], celsius, dt);
        _lying[mapId] = SnowLying.Of(pack, _lying.TryGetValue(mapId, out var last) ? last : null, tracks);
        return pack;
    }

    private static readonly QueryDescription Movers = new QueryDescription().WithAll<Transform, EntityType>().WithAny<Velocity, PlayerComponent>();

    /// <summary>
    /// The map's vehicles and walkers pressing the snow where they are now (SnowFootprints): the same things, read
    /// the same way, as each client presses from what the server sends it, at the map's clock <paramref name="now"/>, s.
    /// Nothing while no snow lies.
    /// </summary>
    public static void Press(string mapId, World world, double now)
    {
        if (!_tracks.TryGetValue(mapId, out var tracks) || !tracks.Lying) return;
        world.Query(in Movers, (Entity e, ref Transform t, ref EntityType type) =>
        {
            if (type is not (EntityType.Player or EntityType.NPC) || world.Has<OccupantComponent>(e)) return;
            bool onFoot = !world.Has<PlayerComponent>(e) || world.Get<PlayerComponent>(e).IsGrounded;
            string? sound = world.Has<SoundEmitterComponent>(e) ? world.Get<SoundEmitterComponent>(e).SoundId : null;
            if (SnowFootprints.Of(sound, onFoot) is { } footprint)
                tracks.Press(e.Id, now, t.Position, t.Rotation, footprint);
        });
    }

    /// <summary>The snow or ice that is the surface on a map's beds (SnowLying): none before its first tick.</summary>
    public static SnowLying LyingOn(string? mapId)
        => mapId != null && _lying.TryGetValue(mapId, out var l) ? l : SnowLying.None;

    /// <summary>A map's snow, or null before its first tick.</summary>
    public static SnowPack? PackOf(string mapId) => _maps.TryGetValue(mapId, out var p) ? p : null;

    /// <summary>What wheels and feet have pressed on a map, or null before its first tick.</summary>
    public static SnowTracks? TracksOf(string mapId) => _tracks.TryGetValue(mapId, out var t) ? t : null;

    /// <summary>Tests: forgets every map.</summary>
    internal static void Reset() { _maps.Clear(); _tracks.Clear(); _lying.Clear(); }
}
