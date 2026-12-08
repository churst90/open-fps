using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace OpenFPS.Graphics;

/// <summary>
/// The texture sets the world is drawn with (docs/GRAPHICS.md section 5, stage 4): the manifest tools/textures/pack.py
/// wrote, and the files it names, from the cache on disk (by sha256: LocalApplicationData/OpenFPS/textures,
/// OPENFPS_TEXTURE_CACHE to move it or "off"), else fetched once from the texture host, a URL or a folder
/// (OPENFPS_TEXTURES). Every file is checked against its sha256 before it is kept or used. Fetching and reading run
/// off the caller's thread: the caller says what it wants and takes what is ready when it next looks. Without a host
/// nothing is fetched and every surface keeps its card's flat colour.
/// </summary>
public sealed class SurfaceTextures
{
    /// <summary>One packed file: where it is under the host, its sha256 in hex and its length.</summary>
    public sealed record Map(string File, string Sha256, long Bytes);

    /// <summary>
    /// A set at one resolution: its size in texels, the linear mean of its colour and of its roughness (the shader
    /// divides by these, so the card sets the level), and its two files: colour with roughness in alpha, and normals.
    /// </summary>
    public sealed record Tier(int Width, int Height, Vector3 MeanColor, float MeanRoughness, Map Color, Map Normal);

    /// <summary>A set: its id as in <see cref="OpenFPS.Materials.SurfaceSets"/>, its page, who made it, its tiers.</summary>
    public sealed record Set(string Id, string Page, IReadOnlyList<string> Authors, IReadOnlyDictionary<string, Tier> Tiers);

    /// <summary>A set's files, read and checked, at the tier asked for.</summary>
    public sealed record Ready(string Id, Tier Tier, byte[] Color, byte[] Normal);

    /// <summary>The full tier, and the one for slower machines (Cody, 2026-12-08).</summary>
    public const string Full = "2k", Light = "1k";

    /// <summary>The packed sets by id, from the manifest built into this library.</summary>
    public static IReadOnlyDictionary<string, Set> Manifest { get; } = Load();

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };

    private readonly object _lock = new();
    private readonly HashSet<string> _asked = new(StringComparer.Ordinal);
    private readonly List<Ready> _ready = new();
    private readonly List<string> _failed = new();
    // Two files on the wire at once: a city's thirty sets arrive in turn rather than all crawling together.
    private readonly SemaphoreSlim _fetching = new(2);
    private int _inFlight;

    /// <summary>Where the files come from: an http(s) URL or a folder; null fetches nothing.</summary>
    public string? Host { get; init; } = Env("OPENFPS_TEXTURES");

    /// <summary>Where fetched files are kept between sessions; null keeps none.</summary>
    public string? Folder { get; init; } = DefaultFolder();

    /// <summary>Which tier to fetch, <see cref="Full"/> or <see cref="Light"/>.</summary>
    public string TierName { get; init; } = Env("OPENFPS_TEXTURE_TIER") == Light ? Light : Full;

    /// <summary>Runs a fetch off the caller's thread; in place in a test.</summary>
    public Func<Func<Task>, Task> Runner { get; init; } = work => Task.Run(work);

    private static string? Env(string name)
    {
        string? v = System.Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(v) ? null : v;
    }

    private static string? DefaultFolder()
    {
        string? env = Env("OPENFPS_TEXTURE_CACHE");
        if (env == "off") return null;
        if (env != null) return env;
        string root = System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData);
        return string.IsNullOrEmpty(root) ? null : Path.Combine(root, "OpenFPS", "textures");
    }

    /// <summary>Asks for a set, once: it turns up in <see cref="TakeReady"/> when its files are here and checked.
    /// False if the manifest has no such set or tier.</summary>
    public bool Want(string id)
    {
        if (!Manifest.TryGetValue(id, out var set) || !set.Tiers.TryGetValue(TierName, out var tier)) return false;
        lock (_lock)
            if (!_asked.Add(id)) return true;
        Interlocked.Increment(ref _inFlight);
        _ = Runner(() => Fetch(id, tier));
        return true;
    }

    /// <summary>Whether a set asked for is still being read or fetched.</summary>
    public bool Busy => Volatile.Read(ref _inFlight) > 0;

    /// <summary>The sets that have arrived since the last call.</summary>
    public List<Ready> TakeReady()
    {
        lock (_lock)
        {
            var ready = new List<Ready>(_ready);
            _ready.Clear();
            return ready;
        }
    }

    /// <summary>Why the sets that could not be had failed, one line each.</summary>
    public IReadOnlyList<string> Failures
    {
        get { lock (_lock) return _failed.ToList(); }
    }

    private async Task Fetch(string id, Tier tier)
    {
        try
        {
            byte[]? color = await Get(tier.Color), normal = color == null ? null : await Get(tier.Normal);
            lock (_lock)
                if (color != null && normal != null) _ready.Add(new Ready(id, tier, color, normal));
                else _failed.Add($"{id}: no texture host (OPENFPS_TEXTURES)");
        }
        catch (Exception e) when (e is IOException or HttpRequestException or UnauthorizedAccessException
                                      or InvalidDataException or TaskCanceledException or UriFormatException)
        {
            lock (_lock) _failed.Add($"{id}: {e.Message}");
        }
        finally
        {
            Interlocked.Decrement(ref _inFlight);
        }
    }

    // A file from the cache, else the host; null when there is neither.
    private async Task<byte[]?> Get(Map map)
    {
        string? kept = Folder == null ? null : Path.Combine(Folder, map.Sha256 + ".ktx2");
        if (kept != null && File.Exists(kept))
        {
            var bytes = await File.ReadAllBytesAsync(kept);
            if (Matches(bytes, map)) return bytes;
            File.Delete(kept);
        }
        if (Host == null) return null;
        await _fetching.WaitAsync();
        byte[] got;
        try
        {
            got = Host.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                  || Host.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                ? await Http.GetByteArrayAsync(new Uri(new Uri(Host.TrimEnd('/') + "/"), map.File))
                : await File.ReadAllBytesAsync(Path.Combine(Host, map.File));
        }
        finally { _fetching.Release(); }
        if (!Matches(got, map)) throw new InvalidDataException($"{map.File} is not the file the manifest names");
        if (kept != null)
        {
            Directory.CreateDirectory(Folder!);
            string part = kept + ".part";
            await File.WriteAllBytesAsync(part, got);
            File.Move(part, kept, overwrite: true);
        }
        return got;
    }

    private static bool Matches(byte[] bytes, Map map)
        => bytes.LongLength == map.Bytes && Convert.ToHexStringLower(SHA256.HashData(bytes)) == map.Sha256;

    private static IReadOnlyDictionary<string, Set> Load()
    {
        using var stream = typeof(SurfaceTextures).Assembly.GetManifestResourceStream("SurfaceTextures.json")
                           ?? throw new InvalidOperationException("SurfaceTextures.json is not built into OpenFPS.Graphics");
        using var doc = JsonDocument.Parse(stream);
        var sets = new Dictionary<string, Set>(StringComparer.Ordinal);
        foreach (var s in doc.RootElement.GetProperty("sets").EnumerateObject())
        {
            var tiers = new Dictionary<string, Tier>(StringComparer.Ordinal);
            foreach (var t in s.Value.GetProperty("tiers").EnumerateObject())
            {
                var v = t.Value;
                var mean = v.GetProperty("meanColor").EnumerateArray().Select(e => e.GetSingle()).ToArray();
                tiers[t.Name] = new Tier(v.GetProperty("width").GetInt32(), v.GetProperty("height").GetInt32(),
                                         new Vector3(mean[0], mean[1], mean[2]), v.GetProperty("meanRoughness").GetSingle(),
                                         MapOf(v.GetProperty("color")), MapOf(v.GetProperty("normal")));
            }
            var authors = s.Value.GetProperty("authors").EnumerateArray().Select(e => e.GetString() ?? "").ToList();
            sets[s.Name] = new Set(s.Name, s.Value.GetProperty("page").GetString() ?? "", authors, tiers);
        }
        return sets;
    }

    private static Map MapOf(JsonElement e)
        => new(e.GetProperty("file").GetString() ?? "", e.GetProperty("sha256").GetString() ?? "", e.GetProperty("bytes").GetInt64());
}
