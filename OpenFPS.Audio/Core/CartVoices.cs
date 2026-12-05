using OpenFPS.Sound.Core;
using Serilog;

namespace OpenFPS.Audio.Core;

/// <summary>
/// The shopping cart's rolling for the game (docs/CONTACT_IN_TIME.md section 19): a family's stored takes (CartRenderCache)
/// read on a worker, crossed into one loop (CartTakes.Loop) and registered as a sound of its own, so the voice that plays
/// it is an ordinary recording's: placed, blocked, reflected and reverberated. Until a family is in, its cart is silent;
/// nothing here runs in the frame but the hand-over of a finished loop.
/// </summary>
internal sealed class CartVoices
{
    private readonly AudioEngineFacade _audio;
    private readonly Dictionary<string, CartLoop> _ready = new(StringComparer.Ordinal);
    private readonly HashSet<string> _building = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failed = new(StringComparer.Ordinal);
    private readonly System.Collections.Concurrent.ConcurrentQueue<(string Family, CartLoop? Loop)> _done = new();

    /// <summary>Load on the calling thread (a test, a replay), not a worker.</summary>
    public bool RenderInPlace { get; init; }

    public CartVoices(AudioEngineFacade audio) => _audio = audio;

    /// <summary>The most carts that have a voice at once: the nearest few, as a person hears a trolley near them and
    /// not the row in the bay across the car park. Each is two voices (the walk's and the run's) while it crosses
    /// between them, one otherwise.</summary>
    public const int MostCarts = 4;

    /// <summary>The build of the pushed thing an emitter's sound id names ("pushed:cart" gives "cart"), if it is a
    /// cart the game has takes of.</summary>
    public static bool TryBuild(string? soundId, out string build)
    {
        build = "";
        if (soundId == null || !soundId.StartsWith(CartTakes.PushedPrefix, StringComparison.OrdinalIgnoreCase)) return false;
        build = soundId[CartTakes.PushedPrefix.Length..].ToLowerInvariant();
        return Array.IndexOf(CartTakes.GameBuilds, build) >= 0;
    }

    /// <summary>A family's loop if it is in; otherwise starts it. Game thread.</summary>
    public bool TryGet(string build, string floor, string load, string pace, out CartLoop loop)
    {
        Drain();
        loop = default!;
        string family = CartTakes.FamilyKey(build, floor, load, pace);
        if (_ready.TryGetValue(family, out var r)) { loop = r; return true; }
        if (_failed.Contains(family) || !_building.Add(family)) return false;
        if (RenderInPlace) { _done.Enqueue((family, Build(build, floor, load, pace, family))); Drain(); }
        else OpenFPS.Native.Platform.FlushToZero.Ahead("a cart's takes",
                 () => _done.Enqueue((family, Build(build, floor, load, pace, family))));
        if (_ready.TryGetValue(family, out r)) { loop = r; return true; }
        return false;
    }

    private CartLoop? Build(string build, string floor, string load, string pace, string family)
    {
        OpenFPS.Audio.Core.PlacementThread.Heavy("A cart's takes");
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var takes = new List<CartTakes.Take>();
            for (int i = 0; i < CartTakes.Takes; i++)
                takes.Add(_audio.CartRenders.Take(CartTakes.Key(build, floor, load, pace, i)));
            var loop = CartTakes.Loop(takes);
            Log.Information("Cart {Family}: {Takes} takes crossed into a {Seconds:F1} s loop, {Level:F1} dB at a metre; ready in {Ms} ms",
                            family, takes.Count, loop.Pcm.Length / (double)CartTakes.Rate, loop.DeclaredDb, clock.ElapsedMilliseconds);
            return new CartLoop(SoundIdOf(family), loop.Pcm, loop.DeclaredDb);
        }
        catch (Exception ex)
        {
            Log.Warning("Cart: could not make {Family}: {Message}", family, ex.Message);
            return null;
        }
    }

    /// <summary>The sound id a family's loop plays under.</summary>
    internal static string SoundIdOf(string family) => "cartloop:" + family;

    /// <summary>Registers what the workers have finished, on the thread that owns the engine.</summary>
    private void Drain()
    {
        while (_done.TryDequeue(out var done))
        {
            _building.Remove(done.Family);
            if (done.Loop is not { } l) { _failed.Add(done.Family); continue; }
            if (!_audio.RegisterSynthesisedSoundFloat(l.SoundId, l.Pcm, CartTakes.Rate)) continue;   // the engine is not up: asked again
            _ready[done.Family] = l;
        }
    }
}

/// <summary>A family's loop, registered under <see cref="SoundId"/>, with the level the loudest second of it stands for.</summary>
internal sealed record CartLoop(string SoundId, float[] Pcm, float DeclaredDb)
{
    public double Seconds => Pcm.Length / (double)CartTakes.Rate;
}
