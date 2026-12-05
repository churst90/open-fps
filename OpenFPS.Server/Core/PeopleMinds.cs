using System.Numerics;

namespace OpenFPS.Server.Systems;

/// <summary>
/// One server-side mind for every person, by map and body id. Nothing here goes on a wire and nothing
/// is static: the hosts that step people share one of these, so a walker's ear and the walker's own
/// step read the same mind.
/// </summary>
public sealed class PeopleMinds
{
    private readonly Dictionary<(string MapId, int Id), Mind> _minds = new();

    /// <summary>
    /// The mind of one person, made on first use. Traits come from the person's seed unless the host
    /// hands in the person's own (a character's data); the same person always gets the same traits.
    /// </summary>
    public Mind For(string mapId, int id, string voice, MindTraits? traits = null)
    {
        if (_minds.TryGetValue((mapId, id), out var found)) return found;
        int seed = MindTraits.SeedFor(mapId, id, voice);
        var mind = traits is { } t ? new Mind(t, seed) : new Mind(seed);
        _minds[(mapId, id)] = mind;
        return mind;
    }

    public bool TryGet(string mapId, int id, out Mind mind) => _minds.TryGetValue((mapId, id), out mind!);

    /// <summary>What a person perceived, and the fear it left them in: a frightened person shouts.</summary>
    public float Witness(string mapId, int id, string voice, in Witnessed e, double now)
    {
        var mind = For(mapId, id, voice);
        mind.Perceive(e, now);
        return mind.Fear;
    }

    /// <summary>A person gone from the map: their mind goes with them, memory and all.</summary>
    public void Forget(string mapId, int id) => _minds.Remove((mapId, id));

    /// <summary>Forgets every mind on a map, for a map torn down or reloaded.</summary>
    public void ForgetMap(string mapId)
    {
        foreach (var key in _minds.Keys.Where(k => k.MapId == mapId).ToList()) _minds.Remove(key);
    }
}
