using System.Security.Cryptography;
using System.Text.Json;
using BCrypt.Net;
using Serilog;

namespace OpenFPS.Server.Repositories;

/// <summary>
/// One-time passwords administrators give players who forgot theirs (/resetpassword): in
/// password_resets.json beside friends.json, stored as bcrypt hashes, good for 24 hours and gone once
/// used. A file and not a table because the accounts database is changing its schema in another work.
/// Locked: commands run on the tick thread and password checks on the pool. A save writes a temporary
/// file, flushes it to disk and renames it over the old one, so a crash leaves the old file whole.
/// </summary>
public sealed class PasswordResetRepository
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    public const int Length = 12;
    private const string Alphabet = "abcdefghjkmnpqrstuvwxyz23456789";

    private sealed class Entry
    {
        public string Hash { get; set; } = "";
        public DateTime ExpiresUtc { get; set; }
    }

    private readonly string? _path;
    private readonly object _lock = new();
    private Dictionary<string, Entry> _resets = new(StringComparer.OrdinalIgnoreCase);

    public int WorkFactor { get; }

    public PasswordResetRepository(string? path, int workFactor = SqliteUserRepository.DefaultWorkFactor)
    {
        _path = path == null ? null : Path.GetFullPath(path);
        WorkFactor = workFactor;
        Load();
    }

    private static string Key(string username) => username.Trim().ToLowerInvariant();

    private void Load()
    {
        if (_path == null) return;
        try
        {
            if (!File.Exists(_path)) return;
            var loaded = JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllText(_path));
            if (loaded == null) return;
            _resets = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in loaded)
                if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.Hash))
                    _resets[Key(kv.Key)] = new Entry { Hash = kv.Value.Hash, ExpiresUtc = kv.Value.ExpiresUtc };
        }
        catch (Exception ex)
        {
            // A damaged file must not take the server down or be overwritten: kept beside itself.
            Log.Error(ex, "PasswordResetRepository: could not read {Path}; starting with no resets and keeping the file as .bad.", _path);
            try { File.Copy(_path, _path + ".bad", overwrite: true); } catch { }
        }
    }

    private void Save()
    {
        if (_path == null) return;
        string? dir = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        string tmp = _path + ".tmp";
        string json = JsonSerializer.Serialize(_resets, new JsonSerializerOptions { WriteIndented = true });
        using (var stream = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(json);
            writer.Flush();
            stream.Flush(flushToDisk: true);
        }
        File.Move(tmp, _path, overwrite: true);
    }

    private static string Generate()
    {
        Span<char> chars = stackalloc char[Length];
        for (int i = 0; i < chars.Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return $"{new string(chars[..4])}-{new string(chars[4..8])}-{new string(chars[8..])}";
    }

    /// <summary>Makes a new one-time password for a name, replacing any earlier one, and returns it once:
    /// only its bcrypt hash is kept.</summary>
    public string Create(string username, DateTime nowUtc)
    {
        string password = Generate();
        string hash = BCrypt.Net.BCrypt.HashPassword(password, WorkFactor);
        lock (_lock)
        {
            Prune(nowUtc);
            _resets[Key(username)] = new Entry { Hash = hash, ExpiresUtc = nowUtc + Lifetime };
            Save();
        }
        return password;
    }

    /// <summary>Whether the password is a live one-time password for the name; an expired one is dropped.</summary>
    public bool Verify(string username, string password, DateTime nowUtc)
    {
        string key = Key(username);
        Entry? entry;
        lock (_lock)
        {
            if (!_resets.TryGetValue(key, out entry)) return false;
            if (entry.ExpiresUtc <= nowUtc) { _resets.Remove(key); Save(); return false; }
        }
        bool ok;
        try { ok = BCrypt.Net.BCrypt.Verify(password, entry.Hash); }
        catch (SaltParseException)
        {
            ok = false;
            Log.Error("PasswordResetRepository: a stored one-time password hash for '{User}' is damaged.", key);
        }
        if (!ok) return false;
        lock (_lock)
        {
            // A newer reset may have replaced this one while bcrypt ran; only this one is spent.
            return _resets.TryGetValue(key, out var now) && ReferenceEquals(now, entry);
        }
    }

    /// <summary>Spends the one-time password for a name, after it was used to set a new password.</summary>
    public bool Remove(string username)
    {
        lock (_lock)
        {
            if (!_resets.Remove(Key(username))) return false;
            Save();
            return true;
        }
    }

    /// <summary>Whether the name has a live one-time password at this moment.</summary>
    public bool Has(string username, DateTime nowUtc)
    {
        lock (_lock)
            return _resets.TryGetValue(Key(username), out var entry) && entry.ExpiresUtc > nowUtc;
    }

    private void Prune(DateTime nowUtc)
        => _resets = _resets.Where(kv => kv.Value.ExpiresUtc > nowUtc)
                            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.OrdinalIgnoreCase);
}
