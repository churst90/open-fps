using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.Audio.Core;

/// <summary>
/// The shopping cart's stored takes kept on disk (docs/CONTACT_IN_TIME.md section 20), as the door models' renders are
/// (<see cref="DoorRenderCache"/>): CarrierSolver takes a core's ten to twenty seconds for ten seconds of cart, so each take
/// is rendered once, by the lab's --prerender-carts, shipped with the client and read from there, then from the
/// player's own folder.
///
/// Its own folder, beside the doors' in rendercache: "cart-" and <see cref="Name"/>, a hash of the cart model's sources
/// (<see cref="CartModelFingerprint"/>: the solver and everything it is made of) and <c>Version</c>. A door change never
/// renders the carts again, and a solver change never renders the doors. The doors' prune of stale folders leaves
/// carts' alone and this one's prune leaves the doors', so each cache clears only its own old builds.
/// </summary>
public sealed class CartRenderCache
{
    /// <summary>The manual lever for a change the fingerprint cannot see (the headroom, the sample rate, the format).</summary>
    private const int Version = 1;

    private const string Prefix = "cart-";

    /// <summary>The folder name for this build's cart model: its sources' hash and the version.</summary>
    public static string Name => Prefix + CartModelFingerprint.Hash + "-v" + Version;

    /// <summary>Whether a folder of the render cache is a cart cache's, of whatever build.</summary>
    internal static bool IsCartFolder(string name) => name.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>The takes beside the doors' renders in the folders <paramref name="paths"/> names.</summary>
    public CartRenderCache(AudioDataPaths paths)
        : this(Beside(paths.RenderCache), Beside(paths.ShippedRenderCache)) { }

    private static string? Beside(string? doorFolder)
    {
        var parent = doorFolder == null ? null : Directory.GetParent(doorFolder);
        return parent == null ? null : Path.Combine(parent.FullName, Name);
    }

    /// <param name="folder">Where takes are written, and read after the shipped folder; null keeps none (the
    /// lab's prerender gives the folder it is filling).</param>
    /// <param name="shippedFolder">The takes shipped with the program, read only; null for none.</param>
    public CartRenderCache(string? folder, string? shippedFolder)
    {
        Folder = folder;
        ShippedFolder = shippedFolder;
    }

    /// <summary>Where takes are written, and read after the shipped folder. Null: none are kept.</summary>
    public string? Folder { get; }

    /// <summary>The takes shipped with the program, read only.</summary>
    public string? ShippedFolder { get; }

    private int _pruned;

    /// <summary>A kept take of <paramref name="key"/> (<see cref="CartTakes.Key"/>).</summary>
    public bool TryLoad(string key, out CartTakes.Take take)
    {
        take = default;
        if (!RenderFiles.TryLoad(new[] { ShippedFolder, Folder }, key, Version, out var pcm, out float fullScaleDb)) return false;
        take = new CartTakes.Take(pcm, fullScaleDb);
        return true;
    }

    /// <summary>Keeps a take; any failure only means it is rendered again next time.</summary>
    public void Store(string key, CartTakes.Take take)
    {
        string? dir = Folder;
        if (dir == null || take.Pcm.Length == 0) return;
        PruneOtherBuilds(dir);
        RenderFiles.Store(dir, key, Version, take.Pcm, take.FullScaleDb);
    }

    /// <summary>Clears the player's takes for other builds, as the world starts (AudioEngineFacade): a build that reads
    /// every one it plays from the shipped folder stores none, and its store is where they were cleared before.</summary>
    public void ClearOldBuilds()
    {
        if (Folder is { } dir) PruneOtherBuilds(dir);
    }

    /// <summary>The player's takes for other builds of the cart model are stale: removed, once a run.</summary>
    private void PruneOtherBuilds(string dir)
    {
        if (Interlocked.Exchange(ref _pruned, 1) == 1) return;
        try
        {
            var parent = Directory.GetParent(dir);
            if (parent == null || !string.Equals(parent.Name, "rendercache", StringComparison.OrdinalIgnoreCase)) return;
            foreach (var other in parent.GetDirectories())
                if (IsCartFolder(other.Name) && !string.Equals(other.Name, Name, StringComparison.OrdinalIgnoreCase))
                    other.Delete(recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The take of <paramref name="key"/>: kept, or rendered here (ten to twenty seconds of a core) and kept. Never on the
    /// game's thread.</summary>
    public CartTakes.Take Take(string key)
    {
        if (TryLoad(key, out var kept)) return kept;
        var rendered = CartTakes.Render(key);
        Store(key, rendered);
        return rendered;
    }
}
