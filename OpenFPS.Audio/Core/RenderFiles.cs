using System.Security.Cryptography;
using System.Text;

namespace OpenFPS.Audio.Core;

/// <summary>
/// The file a kept render is (DoorRenderCache, CartRenderCache): one file per key, named by the key's hash, holding the
/// key, the level full scale stands for, the render's own peak and its samples as 16 bits scaled by that peak, so a render
/// over full scale (a car window) is not clipped. Half the size of floats, and the shipped folders are in every Windows
/// zip.
/// </summary>
internal static class RenderFiles
{
    private const int Magic = 0x4352464F;   // "OFRC"

    /// <summary>The longest render a file may hold, samples: two minutes at 48 kHz.</summary>
    private const int MostSamples = 48000 * 120;

    internal static string FileName(string key)
        => Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant() + ".pcm";

    /// <summary>The render of <paramref name="key"/> in the first of <paramref name="folders"/> that has it (a null one is
    /// skipped), written by <paramref name="version"/> of the format.</summary>
    internal static bool TryLoad(IEnumerable<string?> folders, string key, int version, out float[] pcm, out float fullScaleDb)
    {
        pcm = Array.Empty<float>(); fullScaleDb = 0f;
        string name = FileName(key);
        foreach (string? dir in folders)
        {
            if (dir == null) continue;
            string path = Path.Combine(dir, name);
            try
            {
                if (!File.Exists(path)) continue;
                using var r = new BinaryReader(File.OpenRead(path));
                if (r.ReadInt32() != Magic || r.ReadInt32() != version) continue;
                if (r.ReadString() != key) continue;     // a hash collision, or a file for another key
                fullScaleDb = r.ReadSingle();
                float peak = r.ReadSingle();
                int n = r.ReadInt32();
                if (n < 0 || n > MostSamples || !float.IsFinite(peak)) continue;
                var bytes = r.ReadBytes(n * sizeof(short));
                if (bytes.Length != n * sizeof(short)) continue;
                var samples = new short[n];
                Buffer.BlockCopy(bytes, 0, samples, 0, bytes.Length);
                pcm = new float[n];
                float scale = peak / 32767f;
                for (int i = 0; i < n; i++) pcm[i] = samples[i] * scale;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or EndOfStreamException)
            {
                // A half-written file or an unreadable folder: render.
            }
        }
        return false;
    }

    /// <summary>Writes a render to a temporary file and moves it, so a reader never sees half of it. Any failure only
    /// means it is rendered again next time.</summary>
    internal static void Store(string dir, string key, int version, float[] pcm, float fullScaleDb)
    {
        try
        {
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, FileName(key));
            string tmp = path + "." + System.Environment.CurrentManagedThreadId + ".tmp";
            using (var w = new BinaryWriter(File.Create(tmp)))
            {
                float peak = 0f;
                foreach (float v in pcm) if (float.IsFinite(v)) peak = MathF.Max(peak, MathF.Abs(v));
                if (peak <= 0f) peak = 1f;
                var samples = new short[pcm.Length];
                for (int i = 0; i < pcm.Length; i++)
                    samples[i] = float.IsFinite(pcm[i]) ? (short)MathF.Round(Math.Clamp(pcm[i] / peak, -1f, 1f) * 32767f) : (short)0;
                w.Write(Magic); w.Write(version); w.Write(key); w.Write(fullScaleDb); w.Write(peak); w.Write(pcm.Length);
                var bytes = new byte[samples.Length * sizeof(short)];
                Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
                w.Write(bytes);
            }
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
