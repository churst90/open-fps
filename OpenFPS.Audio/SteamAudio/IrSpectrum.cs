using System.Runtime.InteropServices;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// The simulator's reflection result as plain samples, without running it through a convolution.
///
/// Steam Audio hands the result back as an opaque handle (IPLReflectionEffectIR), and the only documented way
/// to get the samples out is to convolve an impulse with it, which costs its partitions squared (375 of them
/// for a 2 s result in 256-sample blocks: 57 to 118 ms a trace). The handle in fact holds three buffers (the
/// simulator's triple buffer; the one the effect reads is the second), each the result already cut into
/// blocks and transformed: for every channel and every block, frame + 1 complex bins of the block's
/// zero-padded FFT. Inverting those is the same IR to float rounding (3e-7 of the peak against the convolution
/// on the same trace, every channel) in a hundredth of the time.
///
/// The layout is not in the header, so it is checked on every read (the counts must agree with each other and
/// with the block the caller expects) and a read that does not fit is refused: the caller then convolves as
/// before. The bank's Steam Audio is the one in lib/; a different build that moves the fields falls back
/// rather than reading wrong samples.
/// </summary>
internal static class IrSpectrum
{
    /// <summary>The Steam Audio library the layout below was found in and tested against (lib/libphonon.so as of
    /// 2026-12-13). The handle is read through raw offsets, which a wrong guess turns into an access violation
    /// that cannot be caught, so any other build (the MSVC one on Windows included) convolves as before.</summary>
    private const string TestedSha256 = "faf7c4d69e0f104366f6553cda38d3f946f761f7db223baf12663f6fbf2387da";

    /// <summary>How far the direct read may sit from the convolution on the first trace, as a share of the omni peak.</summary>
    public const double Tolerance = 1e-5;

    private static volatile bool _disabled;
    private static readonly Lazy<bool> Known = new(CheckLibrary);

    /// <summary>The direct read may be used: the loaded library is the tested one and no check has failed.</summary>
    public static bool Allowed => !_disabled && Known.Value;

    /// <summary>True once per <paramref name="flag"/> (a static per reader): the caller reads both ways this time.</summary>
    public static bool ClaimFirstCheck(ref int flag) => System.Threading.Interlocked.Exchange(ref flag, 1) == 0;

    /// <summary>The direct read is off for the rest of the session, with one line saying why.</summary>
    public static void Disable(string why)
    {
        if (_disabled) return;
        _disabled = true;
        Serilog.Log.Warning("Steam Audio's result is read by convolution, not directly: {Why}.", why);
    }

    /// <summary>Hashes the phonon library the process has mapped (Linux: the path in /proc/self/maps, not a guess at
    /// where it lives). Anywhere else, or on any doubt, false.</summary>
    private static bool CheckLibrary()
    {
        try
        {
            if (!OperatingSystem.IsLinux()) { Serilog.Log.Information("Steam Audio's result is read by convolution: the direct read is only tested on Linux."); return false; }
            string? path = null;
            foreach (var line in File.ReadLines("/proc/self/maps"))
            {
                int at = line.IndexOf('/');
                if (at < 0) continue;
                var f = line[at..];
                if (f.EndsWith("/libphonon.so", StringComparison.Ordinal)) { path = f; break; }
            }
            if (path == null) { Serilog.Log.Information("Steam Audio's result is read by convolution: the loaded library was not found."); return false; }
            using var fs = File.OpenRead(path);
            string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(fs)).ToLowerInvariant();
            if (sha == TestedSha256) return true;
            Serilog.Log.Information("Steam Audio's result is read by convolution: {Path} is not the library the direct read was tested against.", path);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Serilog.Log.Information("Steam Audio's result is read by convolution: the loaded library could not be hashed.");
            return false;
        }
    }

    /// <summary>The block's spectrum behind the handle, or false if the handle does not look as it should: the
    /// bin count must be <paramref name="frame"/> + 1, the channel count must be <paramref name="channels"/> and
    /// the blocks must cover <paramref name="samples"/>.</summary>
    public static bool TryOpen(IntPtr ir, int channels, int frame, int samples, out IntPtr data, out int parts)
    {
        data = IntPtr.Zero; parts = 0;
        if (ir == IntPtr.Zero) return false;
        var buf = Marshal.ReadIntPtr(ir, 8);
        if (buf == IntPtr.Zero) return false;
        int bins = Marshal.ReadInt32(buf, 0);
        long total = Marshal.ReadInt64(buf, 8);
        data = Marshal.ReadIntPtr(buf, 16);
        parts = Marshal.ReadInt32(buf, 24);
        long arrays = Marshal.ReadInt64(buf, 32);
        return data != IntPtr.Zero && bins == frame + 1 && parts > 0 && (long)parts * frame >= samples
            && arrays == (long)channels * parts && total == (long)bins * arrays;
    }

    /// <summary>Of <paramref name="parts"/> blocks in the buffer (its stride), the first <paramref name="blocks"/> of channels <paramref name="a"/> and <paramref name="b"/> (b below 0: only a) from block
    /// <paramref name="fromPart"/> on, into the same positions of <paramref name="destA"/> and
    /// <paramref name="destB"/>. Two real signals share one complex transform: the spectrum of a + ib inverts to
    /// a in the real part and b in the imaginary one.</summary>
    public static unsafe void ReadPair(IntPtr data, int parts, int blocks, int frame, int a, int b, int fromPart,
        float[] destA, float[]? destB, float[] re, float[] im)
    {
        int bins = frame + 1, n = frame * 2;
        var fft = Fft.Shared(n);
        for (int pt = fromPart; pt < blocks; pt++)
        {
            var pa = (float*)data + ((long)a * parts + pt) * bins * 2;
            var pb = b >= 0 ? (float*)data + ((long)b * parts + pt) * bins * 2 : null;
            // The block's two bins that are real by symmetry (0 and frame) carry no imaginary part.
            re[0] = pa[0]; im[0] = pb != null ? pb[0] : 0f;
            re[frame] = pa[2 * frame]; im[frame] = pb != null ? pb[2 * frame] : 0f;
            for (int k = 1; k < frame; k++)
            {
                float ar = pa[2 * k], ai = pa[2 * k + 1];
                float br = pb != null ? pb[2 * k] : 0f, bi = pb != null ? pb[2 * k + 1] : 0f;
                re[k] = ar - bi; im[k] = ai + br;
                re[n - k] = ar + bi; im[n - k] = br - ai;
            }
            fft.Inverse(re, im);
            int o = pt * frame;
            Array.Copy(re, 0, destA, o, frame);
            if (destB != null) Array.Copy(im, 0, destB, o, frame);
        }
    }

    /// <summary>Sum over blocks <paramref name="fromBlock"/> to <paramref name="toBlock"/> exclusive of the
    /// sample-wise product of channels <paramref name="a"/> and <paramref name="b"/>'s two blocks, by
    /// Parseval on their spectra (the blocks are zero-padded to 2 * frame).</summary>
    public static unsafe double SpectralDot(IntPtr data, int parts, int frame, int a, int b, int fromBlock, int toBlock)
    {
        int bins = frame + 1, n = frame * 2;
        double sum = 0;
        for (int pt = fromBlock; pt < toBlock; pt++)
        {
            var pa = (float*)data + ((long)a * parts + pt) * bins * 2;
            var pb = (float*)data + ((long)b * parts + pt) * bins * 2;
            double s = (double)pa[0] * pb[0] + (double)pa[2 * frame] * pb[2 * frame];
            for (int k = 1; k < frame; k++)
                s += 2.0 * ((double)pa[2 * k] * pb[2 * k] + (double)pa[2 * k + 1] * pb[2 * k + 1]);
            sum += s;
        }
        return sum / n;
    }
}
