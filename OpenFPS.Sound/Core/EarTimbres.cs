using System.Collections.Concurrent;
using OpenFPS.Sound.Hearing;

namespace OpenFPS.Sound.Core;

/// <summary>
/// Each sound's measured one-third-octave shape (<see cref="Timbre"/>) by the id it plays under, for
/// the ear model's law and ranking (docs/EAR_MODEL.md). Measured, never authored: a recording or buffer
/// the first time it plays, a live voice from its own output. A sound not measured yet borrows its
/// folder's (the other takes of the same kind); failing that the law treats it as the reference sound.
/// </summary>
public static class EarTimbres
{
    private static readonly ConcurrentDictionary<string, Timbre> _bySound = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Timbre> _byFolder = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, byte> _pending = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The measured timbre of this sound, or of its folder's sounds, or null.</summary>
    public static Timbre? Find(string? soundId)
    {
        if (string.IsNullOrEmpty(soundId)) return null;
        if (_bySound.TryGetValue(soundId, out var t)) return t;
        // The folder looked up as a span: a string cut from the id was made for every machine on every pass.
        int slash = Math.Max(soundId.LastIndexOf('/'), soundId.LastIndexOf('\\'));
        if (slash > 0 && _byFolder.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(soundId.AsSpan(0, slash), out var f)) return f;
        // An id that is itself a folder of measured sounds: a model's prefab key ("shore:sea_sand"),
        // whose stretches on a map play under keys that carry their geometry ("shore:sea_sand/300/90/20").
        return _byFolder.TryGetValue(soundId, out var own) ? own : null;
    }

    /// <summary>Whether this exact sound has been measured.</summary>
    public static bool Has(string soundId) => _bySound.ContainsKey(soundId);

    public static void Set(string soundId, Timbre timbre)
    {
        if (string.IsNullOrEmpty(soundId)) return;
        _bySound[soundId] = timbre;
        string folder = Folder(soundId);
        if (folder.Length > 0) _byFolder[folder] = timbre;
    }

    /// <summary>Measures a sound's samples off the calling thread, once per id: on <paramref name="run"/> if given (the
    /// audio's work pool; this project does not reach it), else the .NET thread pool.</summary>
    public static void MeasureAsync(string soundId, float[] mono, int sampleRate, Action<Action>? run = null)
    {
        if (string.IsNullOrEmpty(soundId) || mono.Length == 0 || Has(soundId)) return;
        if (!_pending.TryAdd(soundId, 0)) return;
        Action measure = () =>
        {
            try
            {
                var t = Timbre.FromBandPowers(BandAnalyser.Measure(mono, sampleRate), soundId)?.WithGatedRms(Timbre.GatedRms(mono, sampleRate));
                if (t != null) Set(soundId, t);
            }
            catch (Exception ex)
            {
                Serilog.Log.Warning("Ear model: could not measure {Sound}: {Message}", soundId, ex.Message);
            }
        };
        if (run != null) run(measure); else Task.Run(measure);
    }

    /// <summary>Whether a measurement was asked for (finished or not).</summary>
    public static bool Requested(string soundId) => _pending.ContainsKey(soundId) || Has(soundId);

    /// <summary>The law's correction for this sound's timbre at this level over the unweighted law, as this
    /// world hears it, dB; zero with no declared level or no measurement yet.</summary>
    public static float CorrectionDb(OpenFPS.Sound.Hearing.HearingSettings hearing, string? soundId, float levelDb, float workingDistance = 0f)
        => levelDb > 0f ? hearing.TimbreCorrectionDb(levelDb, Find(soundId), workingDistance) : 0f;

    private static string Folder(string soundId)
    {
        int slash = Math.Max(soundId.LastIndexOf('/'), soundId.LastIndexOf('\\'));
        return slash > 0 ? soundId[..slash] : "";
    }

    /// <summary>For tests: forget everything.</summary>
    internal static void Clear()
    {
        _bySound.Clear();
        _byFolder.Clear();
        _pending.Clear();
    }
}
