using OpenFPS.Audio.Fmod;
using OpenFPS.Environment;
using OpenFPS.Physics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Nature;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --litter out=DIR [sec=16]: dry leaves lifted by a gust and set down again, heard from the layer itself. A
/// 16 m square of dry litter is stepped once a second in a wind that rises from calm to a gust and falls back; the
/// voice takes the layer's moving share each step and reads the air at 0.1 m live. Heard standing in the patch, its
/// leaves from half a metre to 9 m off, and written at game level: the loudness law at the default compression, one gain for the set, placed by
/// the loudest second of the strongest gust as the source's level at a metre. Each second's air, moving leaves,
/// strikes and SPL are printed, and each file's rms and peak, so no render is sent unmeasured. The same patch wet
/// is rendered too, and must be silent.
/// </summary>
public static class LitterSpike
{
    private const int Rate = 48000;

    public static int Run(string[] args)
    {
        string? dir = args.FirstOrDefault(a => a.StartsWith("out=", StringComparison.Ordinal))?.Substring(4);
        float sec = args.FirstOrDefault(a => a.StartsWith("sec=", StringComparison.Ordinal)) is { } s
                    && float.TryParse(s.AsSpan(4), System.Globalization.NumberStyles.Float,
                                      System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : 16f;
        if (dir != null) Directory.CreateDirectory(dir);
        var peaks = new List<float>();
        for (int k = 0; k < 200; k++)
            peaks.Add(LitterSynth.RenderStrike(Rate, 1000 + k, LitterSynth.DryStrikeSpeed, Rate / 50).Max(MathF.Abs));
        peaks.Sort();
        Console.WriteLine($"== One dry leaf struck at {LitterSynth.DryStrikeSpeed:F2} m/s: median peak {peaks[100]:F5} Pa at 1 m " +
                          $"(the leaf takes' median click {LitterSynth.DryStrikePascals:F5})");
        var gusts = new[] { 9f, 12f, 15f };
        var renders = gusts.Select(g => Render(g, sec, wet: false, print: true)).ToArray();
        // The source's level: the loudest second of the strongest gust where the ear stands, placed as at a metre.
        double loudest = Enumerable.Range(0, renders[^1].Length / Rate).Max(t => Db(Rms(renders[^1].AsSpan(t * Rate, Rate))));
        float sourceDb = (float)(loudest + 94);
        float compression = Loudness.DefaultCompression;
        var (gain, reference) = Loudness.PlaceAt(sourceDb, compression);
        float atEar = Loudness.RenderedGain(gain, reference, Loudness.AudibleRange(sourceDb, compression), 1f);
        // A voice of the declared level renders at the placed gain: pascals at the ear over the declared level's.
        float scale = (float)(atEar / (20e-6 * Math.Pow(10, sourceDb / 20)));
        Console.WriteLine($"== Game level: source {sourceDb:F1} dB where the ear stands, compression {compression:F2}, gain {20 * Math.Log10(atEar):F1} dB");
        for (int k = 0; k < gusts.Length; k++)
        {
            var game = renders[k].Select(p => p * scale).ToArray();
            Console.WriteLine($"   gust {gusts[k],4:F0} m/s: rms {Db(Rms(game)):F1} dBFS, loudest second {Enumerable.Range(0, game.Length / Rate).Max(t => Db(Rms(game.AsSpan(t * Rate, Rate)))):F1}, peak {Db(game.Max(MathF.Abs)):F1} dBFS");
            if (dir != null) Write(Path.Combine(dir, $"litter_gust_{gusts[k]:F0}ms.wav"), game);
        }
        // The headroom a game voice needs (LitterVoiceState.HeadroomDb): its 10 ms peaks over the level it measures
        // and renders at, the way it measures it, here and with the game's nearest leaves the ear's height away.
        for (int k = 0; k < gusts.Length; k++)
            Console.WriteLine($"   gust {gusts[k],4:F0} m/s: 10 ms peaks over the voice's level, 99.9th percentile {PeakOverLevel(renders[k], 0.999):F1} dB, " +
                              $"highest {PeakOverLevel(renders[k], 1.0):F1} dB");
        var standing = Render(15f, sec, wet: false, print: false, near: 1.6f, far: MathF.Sqrt(4.5f * 4.5f + 1.6f * 1.6f));
        var beside = Render(15f, sec, wet: false, print: false, near: MathF.Sqrt(1.2f * 1.2f + 1.6f * 1.6f), far: MathF.Sqrt(10.2f * 10.2f + 1.6f * 1.6f));
        Console.WriteLine($"   in the game, 15 m/s, standing in the cell: 99.9th percentile {PeakOverLevel(standing, 0.999):F1} dB, highest {PeakOverLevel(standing, 1.0):F1}; " +
                          $"the next cell: {PeakOverLevel(beside, 0.999):F1} dB, highest {PeakOverLevel(beside, 1.0):F1}");
        var wet = Render(15f, sec, wet: true, print: false);
        Console.WriteLine($"   wet litter in the 15 m/s gust: {Db(Rms(wet)) + 94:F1} dB SPL (silent)");
        return 0;
    }

    /// <summary>The 10 m wind each second: calm, a rise to the gust, held, and a fall back.</summary>
    private static float WindAt(int second, float gust, float sec)
    {
        float rise = 3f, hold = sec * 0.4f, fall = rise + hold;
        if (second < rise) return 2f;
        if (second < fall) return gust;
        return MathF.Max(2f, gust - (second - fall) * gust / 3f);
    }

    /// <summary>The 10 ms peaks of <paramref name="pcm"/> over the 1.5 s running level LitterVoiceState renders by,
    /// dB, at the quantile <paramref name="q"/> of the windows where anything is sounding; under the voice's floor
    /// it is the floor the peaks stand over. The renders are pressure where the ear stands, as the voice's are at a
    /// metre when the cell is a metre off; further off the voice's level is higher and its floor lower.</summary>
    private static double PeakOverLevel(float[] pcm, double q)
    {
        int window = Rate / 100;
        double ms = 0, alpha = 1.0 / (LitterVoiceState.LevelSeconds * Rate);
        long n = 0;
        var ratios = new List<double>();
        double peak = 0;
        for (int i = 0; i < pcm.Length; i++)
        {
            double x = pcm[i];
            ms += (x * x - ms) * Math.Max(alpha, 1.0 / ++n);
            peak = Math.Max(peak, Math.Abs(x) / Math.Sqrt(Math.Max(LitterVoiceState.FloorMeanSquare, ms)));
            if ((i + 1) % window == 0) { if (peak > 0) ratios.Add(peak); peak = 0; }
        }
        ratios.Sort();
        return 20 * Math.Log10(ratios[Math.Min(ratios.Count - 1, (int)(q * ratios.Count))]);
    }

    private static float[] Render(float gust, float sec, bool wet, bool print, float near = 0.5f, float far = 0f)
    {
        var field = LitterField.Seed(new[] { Patch() }, moisture: wet ? 1f : 0f);
        // The ear stands in the patch, 4 m from its middle: its leaves from half a metre to a disc of the patch's area.
        var synth = new LitterSynth(Rate, seed: 20261209) { FarMetres = far > 0f ? far : MathF.Sqrt(16f * 16f / MathF.PI), NearMetres = near };
        int seconds = (int)MathF.Ceiling(sec);
        var pcm = new float[seconds * Rate];
        const int control = 240;
        if (print)
            Console.WriteLine($"== Litter, a gust to {gust:F0} m/s at 10 m over a 16 m square of dry leaves, heard standing in it\n" +
                              "   s   wind 10 m   air 0.1 m   aloft   moving leaves   strikes/s   dB SPL");
        for (int t = 0; t < seconds; t++)
        {
            var weather = WindWeather.Steady(WindAt(t, gust, sec), 250f, 0.3f);
            field.Step(weather, null, t, 1f);
            float aloft = 0f;
            for (float x = 4f; x < 16f; x += 8f)
                for (float z = 4f; z < 16f; z += 8f)
                    if (field.TryAt(x, z, out _, out _, out _, out _, out float a)) aloft += a;
            synth.MovingLeaves = aloft * field.CellMetres * field.CellMetres * LitterSynth.LeavesPerSquareMetre;
            float airSum = 0f; int reads = 0;
            for (int i = 0; i < Rate; i++)
            {
                if (i % control == 0)
                {
                    double now = t + i / (double)Rate;
                    var air = WindField.VelocityAt(weather, 8f, LitterField.LiftHeightMetres, 8f, now);
                    synth.AirSpeed = air.Length();
                    synth.Control(control / (float)Rate);
                    airSum += synth.AirSpeed; reads++;
                }
                pcm[t * Rate + i] = synth.Next();
            }
            if (print)
            {
                double db = Db(Rms(pcm.AsSpan(t * Rate, Rate))) + 94;
                Console.WriteLine($"  {t,2}   {WindAt(t, gust, sec),5:F1}       {airSum / reads,5:F2}     {aloft,5:F2}   {synth.MovingLeaves,10:F0}   {synth.StrikesPerSecond,9:F0}   {db,6:F1}");
            }
        }
        return pcm;
    }

    private static GroundPatch Patch()
    {
        const int cells = 8;
        return new GroundPatch(0f, 0f, cells, cells, 2f, new byte[cells * cells], new[] { "Foliage" });
    }

    private static double Rms(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (float v in x) sum += (double)v * v;
        return x.Length > 0 ? Math.Sqrt(sum / x.Length) : 0;
    }

    private static double Db(double rms) => 20 * Math.Log10(Math.Max(1e-12, rms));

    private static void Write(string path, float[] pcm)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = pcm.Length * 4;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)3); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 4); w.Write((short)4); w.Write((short)32);
        w.Write("data"u8); w.Write(bytes);
        foreach (float v in pcm) w.Write(v);
    }
}
