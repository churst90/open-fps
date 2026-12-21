using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Audio.Core;

/// <summary>
/// The door models' renders kept on disk. A door, a lock or a car window takes seconds of a core to
/// render (a glass door up to forty), and a first hearing waits only
/// <see cref="OpenFPS.Client.Core.WorldAudioPlayer.MaxRenderLateness"/> before it is dropped (Cody,
/// 2026-10-05: "it doesn't play a sound for the first few times I open it, then it works").
///
/// Read first from the folder shipped with the client (ASSETS/rendercache/BUILD), then from the player's
/// own cache, both where the host says (AudioDataPaths; one per world, AudioEngineFacade.DoorRenders). Both
/// are named by <see cref="Name"/>, the hash of the door models' sources
/// (<see cref="DoorModelFingerprint"/>) and <c>Version</c>, so a changed model is never played from an
/// old render and other changes to OpenFPS.Common keep them. Glass breaking is not kept: every break has
/// a key of its own.
///
/// Kept at <see cref="TransientSynth.SampleRate"/> and brought to the mixer's rate on registration
/// (WorldAudioPlayer.AtMixerRate). If TransientSynth's rate ever changes, bump <c>Version</c>.
/// </summary>
public sealed class DoorRenderCache
{
    private const int Magic = 0x4352464F;   // "OFRC"
    private const int Version = 2;

    /// <summary>The folder name for this build's door models: their sources' hash and the file version.</summary>
    public static string Name => DoorModelFingerprint.Hash + "-v" + Version;

    /// <summary>The renders in the folders <paramref name="paths"/> names.</summary>
    public DoorRenderCache(AudioDataPaths paths) : this(paths.RenderCache, paths.ShippedRenderCache) { }

    /// <param name="folder">Where renders are written, and read after the shipped folder; null keeps none (the
    /// lab's prerender gives the folder it is filling).</param>
    /// <param name="shippedFolder">The renders shipped with the program, read only; null for none.</param>
    public DoorRenderCache(string? folder, string? shippedFolder)
    {
        Folder = folder;
        ShippedFolder = shippedFolder;
    }

    /// <summary>Where renders are written, and read after the shipped folder. Null: none are kept.</summary>
    public string? Folder { get; }

    /// <summary>The renders shipped with the program, read only.</summary>
    public string? ShippedFolder { get; }

    private int _pruned;

    /// <summary>Whether a key's render is kept: every model key but a pane of glass breaking.</summary>
    public static bool Keeps(string key) => !key.StartsWith(GlassFracture.KeyPrefix, StringComparison.Ordinal);

    /// <summary>A kept render of <paramref name="key"/>, and the level its full scale stands for.</summary>
    public bool TryLoad(string key, out float[] pcm, out float fullScaleDb)
    {
        pcm = Array.Empty<float>(); fullScaleDb = 0f;
        if (!Keeps(key)) return false;
        return RenderFiles.TryLoad(new[] { ShippedFolder, Folder }, key, Version, out pcm, out fullScaleDb);
    }

    /// <summary>Keeps a render. Written to a temporary file and moved, so a reader never sees half of it.
    /// Any failure only means it is rendered again next time.</summary>
    public void Store(string key, float[] pcm, float fullScaleDb)
    {
        string? dir = Folder;
        if (dir == null || !Keeps(key) || pcm.Length == 0) return;
        try
        {
            Directory.CreateDirectory(dir);
            PruneOtherBuilds(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return;
        }
        RenderFiles.Store(dir, key, Version, pcm, fullScaleDb);
    }

    /// <summary>Clears the player's renders for other builds, as the world starts (AudioEngineFacade): a build that reads
    /// every one it plays from the shipped folder stores none, and its store is where they were cleared before.</summary>
    public void ClearOldBuilds()
    {
        if (Folder is { } dir) PruneOtherBuilds(dir);
    }

    /// <summary>The player's renders for other door models are stale: removed, once a run (once a cache: the
    /// game makes one).</summary>
    private void PruneOtherBuilds(string dir)
    {
        if (Interlocked.Exchange(ref _pruned, 1) == 1) return;
        try
        {
            var parent = Directory.GetParent(dir);
            if (parent == null || !string.Equals(parent.Name, "rendercache", StringComparison.OrdinalIgnoreCase)) return;
            foreach (var other in parent.GetDirectories())
                if (!string.Equals(other.Name, Name, StringComparison.OrdinalIgnoreCase) && !CartRenderCache.IsCartFolder(other.Name)
                    && !EngineTables.IsTableFolder(other.Name))
                    other.Delete(recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
