using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Signals;
using OpenFPS.Models;
using Serilog;

namespace OpenFPS.Audio.Core;

/// <summary>
/// Programs played through loudspeakers, each rendered once through its speaker's chain
/// (LoudspeakerChain) on a worker and registered as a sound of its own, so the voice that plays it is an
/// ordinary recording's: placed, blocked, reflected and reverberated. Until its render is in, an emitter
/// is silent (an announcement starts at its next turn, half a second late at most).
///
/// The key carries the speaker's model as well as its name, so a speaker changed in the editor renders
/// again rather than playing the old one's buffer.
/// </summary>
internal sealed class LoudspeakerVoices
{
    private readonly AudioEngineFacade _audio;
    private readonly Dictionary<string, LoudspeakerRender> _ready = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _rendering = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failed = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Collections.Concurrent.ConcurrentQueue<(string Key, LoudspeakerRender? Render)> _done = new();

    /// <summary>Render on the calling thread (a test, a replay), not a worker.</summary>
    public bool RenderInPlace { get; init; }

    public LoudspeakerVoices(AudioEngineFacade audio) => _audio = audio;

    /// <summary>The program <paramref name="program"/> (a resolved recording) through the speaker
    /// <paramref name="speaker"/>, if rendered; otherwise starts it. Game thread.</summary>
    public bool TryGet(string speaker, string program, bool loop, out LoudspeakerRender render)
    {
        Drain();
        render = null!;
        if (!ModelLibrary.TryLoudspeaker(speaker, out var spec))
        {
            if (_failed.Add("speaker:" + speaker))
                Log.Warning("Loudspeaker '{Speaker}' is not a loudspeaker model; {Program} is silent", speaker, program);
            return false;
        }
        string key = KeyFor(speaker, spec, program, loop);
        if (_ready.TryGetValue(key, out var r)) { render = r; return true; }
        if (_failed.Contains(key) || !_rendering.Add(key)) return false;

        if (RenderInPlace) { _done.Enqueue((key, RenderOne(key, spec, program, loop))); Drain(); }
        else OpenFPS.Native.Platform.FlushToZero.Ahead("a loudspeaker's render", () => _done.Enqueue((key, RenderOne(key, spec, program, loop))));
        if (_ready.TryGetValue(key, out r)) { render = r; return true; }
        return false;
    }

    /// <summary>The sound id a speaker's render of a program plays under.</summary>
    internal static string KeyFor(string speaker, LoudspeakerSpec spec, string program, bool loop)
        => Loudspeakers.Key($"{speaker}@{Fingerprint(spec):x8}{(loop ? "~loop" : "")}", program);

    /// <summary>A hash of the model's numbers, the same in every run (a string's own hash is not).</summary>
    private static uint Fingerprint(LoudspeakerSpec spec)
    {
        uint h = 2166136261;
        foreach (char c in System.Text.Json.JsonSerializer.Serialize(spec)) { h ^= c; h *= 16777619; }
        return h;
    }

    private LoudspeakerRender? RenderOne(string key, LoudspeakerSpec spec, string program, bool loop)
    {
        try
        {
            if (!_audio.TryDecodeMono(program, out var mono, out int rate) || mono.Length == 0)
            {
                Log.Warning("Loudspeaker: no recording {Program} to play through {Speaker}", program, spec.Name);
                return null;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var r = LoudspeakerChain.Render(key, spec, mono, rate, _audio.MixerRate, loop);
            Log.Information("Loudspeaker {Key}: {Spl:F1} dB SPL at 1 m on the axis (gated speech), peaks {Peak:F1}; "
                          + "declared {Level:F1} dB full scale; clipped {Clip:P1} of samples, diaphragm to {X:F2} of its travel, "
                          + "compressor {Limit:F1} dB at most; room fed {Radiated:F1} dB under the axis; rendered in {Ms} ms",
                            key, r.SplDb, r.PeakSplDb, r.LevelDb, r.ClippedShare, r.MaxExcursion, r.MaxLimitDb,
                            20f * MathF.Log10(MathF.Max(1e-6f, r.RadiatedGain)), clock.ElapsedMilliseconds);
            return r;
        }
        catch (Exception ex)
        {
            Log.Warning("Loudspeaker: could not render {Key}: {Message}", key, ex.Message);
            return null;
        }
    }

    /// <summary>Registers what the workers have finished, on the thread that owns the engine.</summary>
    private void Drain()
    {
        while (_done.TryDequeue(out var done))
        {
            _rendering.Remove(done.Key);
            if (done.Render is not { } r) { _failed.Add(done.Key); continue; }
            if (!_audio.RegisterSynthesisedSoundFloat(r.Key, r.Pcm, r.Rate)) continue;   // the engine is not up: asked again
            EarTimbres.MeasureAsync(r.Key, r.Pcm, r.Rate, BackgroundWork.Build);
            _ready[r.Key] = r;
        }
    }
}

/// <summary>
/// One track clock for every loudspeaker playing one program: a PA's horns say one announcement together, and a
/// looping program is where the clock has it whichever speaker you come into range of, however often. The clock is
/// the world time (IWorldClock.WorldTime), the one every client and the server agree on, so nothing comes down the
/// wire. Each speaker is heard after its own flight to the ear: a far horn later than a near one by exactly the
/// sound's travel. A program is its recording and how often it repeats (a PA system feeds every horn the same
/// line); before, each horn was its own announcer, its first firing staggered by its id, so the four horns on the
/// speedway's pole said the line 0.9 s apart for ever, and a loop started from its top at every return.
/// </summary>
public static class SharedPrograms
{
    /// <summary>How far ahead of its top leaving the speaker a firing is handed over, s: started with the rest of its
    /// wait as a delay, it begins on its first sample rather than joined a frame or two in.</summary>
    public const double Lead = 0.1;

    /// <summary>A line with less than this left to be heard here is not joined, s: a voice that has just ended
    /// (seen a frame or two late, its flight a little changed since it began) is not begun again on its last
    /// syllable.</summary>
    public const double JoinMargin = 0.25;

    /// <summary>The program <paramref name="recording"/> played every <paramref name="repeatSeconds"/> (0: looped).</summary>
    public static string Key(string recording, float repeatSeconds)
        => recording.ToLowerInvariant() + "|" + repeatSeconds.ToString("R", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Where on the world clock a program's tops fall, s into each <paramref name="period"/>, never 0 nor the
    /// whole period: a hash of the program, the same on every machine, so two programs on one map do not start
    /// together and talk over each other for ever.</summary>
    public static double Phase(string key, double period)
    {
        uint h = 2166136261;
        foreach (char c in key) { h ^= c; h *= 16777619; }
        return (h % 10007u + 1u) / 10008.0 * period;
    }

    /// <summary>
    /// The top of the firing to hand over now, world time, for a program said every <paramref name="period"/> s, a
    /// line <paramref name="lineSeconds"/> long heard <paramref name="flight"/> s after it leaves the speaker: the
    /// next when it leaves within <see cref="Lead"/>, else the one being heard here or still on its way; NaN when
    /// none is (between lines).
    /// </summary>
    public static double Firing(string key, double period, double world, double flight, double lineSeconds)
    {
        double since = Mod(world - Phase(key, period), period);
        double latest = world - since;
        if (period - since <= Lead) return latest + period;
        // A far ear still hearing the one before.
        double earlier = world - (latest - period) - flight;
        if (earlier >= 0.0 && earlier < lineSeconds - JoinMargin) return latest - period;
        return world - latest - flight < lineSeconds - JoinMargin ? latest : double.NaN;
    }

    /// <summary>
    /// Where a voice of a program whose top left its speaker at <paramref name="programStart"/> (world time) starts
    /// in its sound, s, and after how long: what reaches the ear now left the speaker <paramref name="flight"/> s ago.
    /// A loop joins where it is; a line not yet arrived waits out the rest of its flight from its top; one already
    /// over here is not started (From NaN).
    /// </summary>
    public static (double From, double Delay) Join(double programStart, double world, double flight, double length, bool loop)
    {
        double heard = world - programStart - flight;
        if (loop) return (length > 0.0 ? Mod(heard, length) : 0.0, 0.0);
        if (heard < 0.0) return (0.0, -heard);
        return heard < length ? (heard, 0.0) : (double.NaN, 0.0);
    }

    /// <summary>The fade a voice joined <paramref name="from"/> s into its sound comes in over, s: the budget's 80 ms
    /// (a join mid-word is a step otherwise), or as long as what it skipped when that is shorter, at least the
    /// one-shot's 6 ms onset; none from its top.</summary>
    public static double JoinFade(double from)
        => from <= 0.0 ? 0.0 : Math.Clamp(from, 0.006, OpenFPS.Audio.Fmod.FmodAudioProvider.VoiceFadeSeconds);

    private static double Mod(double x, double period) => x - period * Math.Floor(x / period);
}
