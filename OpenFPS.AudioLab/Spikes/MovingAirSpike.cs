using System.Numerics;
using OpenFPS.Environment;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Nature;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --moving-air out=DIR [sec=8]: the moving air heard, lever off beside lever on, at game level. A
/// 12 m bus passes at 14 m/s three metres from the ear, a roadside tree and a small flame; the same
/// weather and seeds are used either side, so the difference is only the bus's air
/// (docs/PHYSICS_BOUNDARY.md 18.20, steps 4 and 5).
///
/// The ear WAVs are stereo at the level the game places the wind (the loudness law, before the master
/// trim and limiter); the tree and flame WAVs are mono at a metre with the same gain --nature uses
/// (−20 dBFS rms = 94 dB SPL). Each pair's rms is printed, so no render is sent unmeasured.
/// </summary>
public static class MovingAirSpike
{
    private const int Rate = 44100, Block = 256;
    private static readonly WindWeather Weather = WindWeather.Steady(4.5f, 250f, 0.25f);
    private static readonly OpenFPS.Sound.Hearing.HearingSettings Hearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    public static int Run(string[] args)
    {
        string? dir = args.FirstOrDefault(a => a.StartsWith("out=", StringComparison.Ordinal))?.Substring(4);
        float sec = Arg(args, "sec=", 8f);
        if (dir != null) Directory.CreateDirectory(dir);
        Hearing.Compression = Loudness.ShippedCompression;
        Console.WriteLine($"== Moving air: weather {Weather.At(0).Speed:F1} m/s from {Weather.At(0).FromDegrees:F0} degrees, " +
                          $"bus at 14 m/s 3 m away; {sec:F0} s");
        Console.WriteLine("   what                    lever off rms dBFS   lever on rms dBFS    change");

        var ear = EarPair(dir, sec);
        var tree = NaturePair(dir, sec, "tree");
        var fire = NaturePair(dir, sec, "flame");
        Row("ear at the kerb", ear.Off, ear.On);
        Row("roadside tree", tree.Off, tree.On);
        Row("flame", fire.Off, fire.On);
        Console.WriteLine("   (the ear is placed by the hearing law; the tree and flame are a metre away, −20 dBFS = 94 dB SPL)");
        return 0;
    }

    private static void Row(string what, double off, double on)
        => Console.WriteLine($"   {what,-23} {off,8:F1}            {on,8:F1}        {on - off,+6:F1} dB");

    private readonly record struct Pair(double Off, double On);

    private static (float[] L, float[] R) RenderEars(bool moving, float sec, int seed = 11)
    {
        var synth = new EarWindSynth(Rate, seed) { Hearing = Hearing };
        var listener = new EarWindListener(new Vector3(0f, 1.7f, 0f), 1.7f, Vector2.Zero, 0f, 1f);
        int n = (int)(sec * Rate);
        var l = new float[n]; var r = new float[n];
        var field = new AirField(AirField.SeedOf("moving-air"));
        for (int i = 0; i < n; i += Block)
        {
            int m = Math.Min(Block, n - i);
            double t = 1000.0 + i / (double)Rate;
            AirWorld? air = null;
            if (moving)
            {
                field.Clear();
                float z = -45f + 14f * (float)(i / (double)Rate);
                field.Add(AirMover.Of(1, new Vector3(3f, 1.6f, z), new Vector3(2.5f, 3.2f, 12f), 0f,
                                     new Vector3(0f, 0f, 14f)));
                air = new AirWorld(field, 1f);
            }
            synth.Control(EarWind.Hear(Weather, listener, t, air));
            synth.Render(l.AsSpan(i, m), r.AsSpan(i, m));
        }
        return (l, r);
    }

    private static Pair EarPair(string? dir, float sec)
    {
        var (ol, or) = RenderEars(false, sec);
        var (nl, nr) = RenderEars(true, sec);
        int skip = Rate;
        double off = Db(Rms(ol.AsSpan(skip))), on = Db(Rms(nl.AsSpan(skip)));
        if (dir != null)
        {
            WriteStereo(Path.Combine(dir, "ear_bus_off.wav"), ol, or);
            WriteStereo(Path.Combine(dir, "ear_bus_on.wav"), nl, nr);
        }
        return new Pair(off, on);
    }

    private static Pair NaturePair(string? dir, float sec, string name)
    {
        // The tree and the flame stand at the kerb, crowns and flames a few metres up.
        var spec = name == "tree" ? (object)ModelLibrary.Presets.Foliage("park_tree")
                                  : ModelLibrary.Presets.Fire("fire_pit/shape=c0.9");
        var (off, on) = (RenderNature(spec, name, false, sec), RenderNature(spec, name, true, sec));
        if (dir != null)
        {
            WriteMono(Path.Combine(dir, $"{name}_bus_off.wav"), off.Select(p => p * 0.1f).ToArray());
            WriteMono(Path.Combine(dir, $"{name}_bus_on.wav"), on.Select(p => p * 0.1f).ToArray());
        }
        NatureSpike.Report($"{name} bus off", off, Rate, calibrated: true);
        NatureSpike.Report($"{name} bus on", on, Rate, calibrated: true);
        return new Pair(Db(Rms(off.AsSpan(Rate))), Db(Rms(on.AsSpan(Rate))));
    }

    private static float[] RenderNature(object spec, string name, bool moving, float sec)
    {
        int n = (int)(sec * Rate);
        var pa = new float[n];
        var field = new AirField(AirField.SeedOf("moving-air"));
        if (spec is FoliageSpec foliage)
        {
            var synth = new FoliageSynth(foliage, Rate, 7);
            for (int i = 0; i < n; i += Block)
            {
                double t = 1000.0 + i / (double)Rate;
                AirWorld? air = null;
                if (moving)
                {
                    field.Clear();
                    float z = -45f + 14f * (float)(i / (double)Rate);
                    field.Add(AirMover.Of(1, new Vector3(3f, 1.6f, z), new Vector3(2.5f, 3.2f, 12f), 0f,
                                         new Vector3(0f, 0f, 14f)));
                    air = new AirWorld(field, 1f);
                }
                synth.ReadWind(Weather, 0f, 0f, t, air);
                synth.Control(Block / (float)Rate);
                for (int k = i; k < Math.Min(n, i + Block); k++) pa[k] = synth.Next();
            }
        }
        else
        {
            var synth = new FireSynth((FireSpec)spec, Rate, 11);
            for (int i = 0; i < n; i += Block)
            {
                double t = 1000.0 + i / (double)Rate;
                AirWorld? air = null;
                if (moving)
                {
                    field.Clear();
                    float z = -45f + 14f * (float)(i / (double)Rate);
                    field.Add(AirMover.Of(1, new Vector3(3f, 1.6f, z), new Vector3(2.5f, 3.2f, 12f), 0f,
                                         new Vector3(0f, 0f, 14f)));
                    air = new AirWorld(field, 1f);
                }
                synth.ReadWind(Weather, 0f, 0f, t, air);
                synth.Control(Block / (float)Rate);
                for (int k = i; k < Math.Min(n, i + Block); k++) pa[k] = synth.Next();
            }
        }
        return pa;
    }

    private static float Arg(string[] args, string name, float fallback)
    {
        string? a = args.FirstOrDefault(x => x.StartsWith(name, StringComparison.Ordinal));
        return a != null && float.TryParse(a[name.Length..], System.Globalization.NumberStyles.Float,
                                           System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : fallback;
    }

    private static double Rms(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (float v in x) sum += v * v;
        return Math.Sqrt(sum / Math.Max(1, x.Length));
    }

    private static double Db(double rms) => 20 * Math.Log10(Math.Max(1e-12, rms));

    private static void WriteMono(string path, float[] pcm) => Write(path, pcm, channels: 1);

    private static void WriteStereo(string path, float[] l, float[] r)
    {
        var pcm = new float[l.Length * 2];
        for (int i = 0; i < l.Length; i++) { pcm[2 * i] = l[i]; pcm[2 * i + 1] = r[i]; }
        Write(path, pcm, channels: 2);
    }

    private static void Write(string path, float[] pcm, int channels)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = pcm.Length * 4;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)3); w.Write((short)channels);
        w.Write(Rate); w.Write(Rate * channels * 4); w.Write((short)(channels * 4)); w.Write((short)32);
        w.Write("data"u8); w.Write(bytes);
        foreach (float v in pcm) w.Write(v);
    }
}
