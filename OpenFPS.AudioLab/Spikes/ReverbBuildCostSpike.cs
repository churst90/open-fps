using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Materials;
using OpenFPS.Native.SteamAudio;
using Box = OpenFPS.Acoustics.AcousticBox;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --reverb-build [reps=60] [rays=8192]: each part of the traced reverb's read-back and build, and of
/// the late field's read-back, timed over fixed inputs after a warm-up; and the bytes each trace
/// allocates on the build thread. No map: a small closed room with the library's own Steam Audio.
/// </summary>
public static class ReverbBuildCostSpike
{
    private const int Rate = 44100, Length = (int)(TracedReverb.DurationSeconds * Rate), Block = TracedReverb.TracedFrame;
    private const int MaxPartitions = Length / Block + 1;

    private static int IArg(string[] a, string k, int d)
    {
        foreach (var s in a)
            if (s.StartsWith(k + "=", StringComparison.Ordinal))
                return int.Parse(s[(k.Length + 1)..], CultureInfo.InvariantCulture);
        return d;
    }

    private static Vector3[] Dirs()
    {
        var d = new Vector3[DiffuseBranch.Count];
        for (int i = 0; i < d.Length; i++) d[i] = DiffuseTail.Direction(i);
        return d;
    }

    private static float[] Trace(int seed, double decaySeconds)
    {
        var r = new Random(seed); var w = new float[Length];
        for (int i = 0; i < Length; i++)
        {
            double g = Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
            w[i] = (float)(g * Math.Exp(-i / (decaySeconds * Rate)));
        }
        return w;
    }

    private static float[][] FirstOrder(float[] w, int seed)
    {
        var r = new Random(seed);
        var c = new float[3][];
        var u = Vector3.Normalize(new Vector3(1f, 0.2f, 0.3f));
        for (int k = 0; k < 3; k++)
        {
            c[k] = new float[w.Length];
            float axis = k == 0 ? u.Y : k == 1 ? u.Z : u.X;
            for (int i = 0; i < w.Length; i++) c[k][i] = w[i] * (axis + (float)(r.NextDouble() * 2 - 1) * 0.15f);
        }
        return c;
    }

    private static double[] Cov(int seed)
    {
        var r = new Random(seed); var c = new double[TracedReverb.Channels];
        c[0] = 1.7 + r.NextDouble();
        for (int k = 1; k < c.Length; k++) c[k] = (r.NextDouble() * 2 - 1) * 0.4;
        return c;
    }

    private static List<EarlyReflections.Solid> Flat()
    {
        var q = Quaternion.Identity;
        return new()
        {
            new(new Vector3(0, 0.04f, 0), new Vector3(8.65f, 0.04f, 17.86f), q, "Carpet"),
            new(new Vector3(0, -0.07f, 0), new Vector3(21f, 0.17f, 90f), q, "Concrete"),
            new(new Vector3(0, 2.735f, 0), new Vector3(20.5f, 0.03f, 89.3f), q, "Plaster"),
            new(new Vector3(4.5f, 1.4f, 0), new Vector3(0.35f, 2.73f, 80f), q, "Brick"),
            new(new Vector3(-4.5f, 1.4f, 0), new Vector3(0.35f, 2.73f, 17.86f), q, "Plaster"),
            new(new Vector3(0, 1.4f, -9.0f), new Vector3(8.65f, 2.73f, 0.2f), q, "Plaster"),
            new(new Vector3(0, 1.4f, 9.0f), new Vector3(8.65f, 2.73f, 0.2f), q, "Plaster"),
        };
    }

    private static List<Box> Room()
    {
        var q = Quaternion.Identity;
        return new()
        {
            new(new Vector3(0, -0.1f, 0), new Vector3(12, 0.2f, 9), q, "Concrete"),
            new(new Vector3(0, 3.1f, 0), new Vector3(12, 0.2f, 9), q, "Concrete"),
            new(new Vector3(-6, 1.5f, 0), new Vector3(0.3f, 3f, 9), q, "Brick"),
            new(new Vector3(6, 1.5f, 0), new Vector3(0.3f, 3f, 9), q, "Wood"),
            new(new Vector3(0, 1.5f, -4.5f), new Vector3(12, 3f, 0.3f), q, "Concrete"),
            new(new Vector3(0, 1.5f, 4.5f), new Vector3(12, 3f, 0.3f), q, "Brick"),
        };
    }

    private static void Stat(string name, List<double> xs, string unit)
    {
        var s = new List<double>(xs);
        s.Sort();
        double P(double q)
        {
            double pos = (s.Count - 1) * q;
            int i = (int)pos; double f = pos - i;
            return s[i] + (s[Math.Min(i + 1, s.Count - 1)] - s[i]) * f;
        }
        Console.WriteLine($"  {name,-22} median {s[s.Count / 2],8:F3} {unit}, p10 {P(0.1),8:F3}, p90 {P(0.9),8:F3}, min {s[0],8:F3}, max {s[^1],8:F3}  ({xs.Count} runs)");
    }

    private static void StatBytes(string name, List<long> xs)
    {
        var s = new List<long>(xs);
        s.Sort();
        Console.WriteLine($"  {name,-22} median {s[s.Count / 2],10:N0} bytes, min {s[0],10:N0}, max {s[^1],10:N0}  ({xs.Count} runs)");
    }

    public static int Run(string[] args)
    {
        int reps = IArg(args, "reps", 60), rays = IArg(args, "rays", TracedReverb.Rays);
        AcousticRegistry.Initialize();
        var cs = Phonon.DefaultContextSettings();
        if (Phonon.iplContextCreate(ref cs, out IntPtr ctx) != Phonon.IPL_STATUS_SUCCESS) { Console.WriteLine("FAIL: no Steam Audio context"); return 1; }
        using var scene = new SteamAudioScene(ctx);
        scene.Build(Room());
        if (!scene.IsBuilt) { Console.WriteLine("FAIL: no scene"); return 1; }

        Console.WriteLine($"reverb build cost: {reps} runs after a warm-up, {rays} rays, {Rate} Hz, {Length} samples\n");

        // The game's read-back and build through TracedReverb's manual lab entry, on one fixed trace point.
        var at = new Vector3(-2f, 1.5f, -1f);
        using var tr = new TracedReverb(ctx, Rate, rays: rays, numThreads: 1)
        {
            ExtractLate = true, Manual = true, PublishInLab = true, ProfileParts = true,
        };
        tr.SetListener(at, 1);
        tr.SetScene(scene);
        var readBack = new List<double>(); var readSpec = new List<double>(); var adopt = new List<double>();
        var early = new List<double>(); var add = new List<double>(); var dir = new List<double>();
        var shares = new List<double>(); var field = new List<double>(); var late = new List<double>();
        var smooth = new List<double>(); var sim = new List<double>(); var step = new List<double>();
        var bytes = new List<long>();
        for (int i = 0; i < reps + 8; i++)
        {
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            var w = tr.TraceAt(at);
            long t1 = Stopwatch.GetTimestamp();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - a0;
            if (w == null) { Console.WriteLine("FAIL: no trace"); return 1; }
            if (i < 8) continue;
            readBack.Add(tr.LastReadBackMs); readSpec.Add(tr.LastReadSpectrumMs); adopt.Add(tr.LastAdoptMs);
            early.Add(tr.LastEarlyCopiesMs); add.Add(tr.LastSmoothAddMs); dir.Add(tr.LastBuildDirectionalMs);
            shares.Add(tr.LastFillLateSharesMs); field.Add(tr.LastBuildDiffuseLateMs); late.Add(tr.LastBuildLateMs);
            smooth.Add(tr.LastSmoothMs); sim.Add(tr.LastRunMs);
            step.Add(tr.LastReadBackMs + tr.LastSmoothMs);
            bytes.Add(allocated);
        }
        Console.WriteLine("TracedReverb, one trace at a fixed point:");
        Stat("simulate", sim, "ms");
        Stat("ReadBack (all)", readBack, "ms");
        Stat("  ReadSpectrum", readSpec, "ms");
        Stat("  Adopt", adopt, "ms");
        Stat("EarlyCopies.From", early, "ms");
        Stat("SmoothTail.Add", add, "ms");
        Stat("BuildDirectional", dir, "ms");
        Stat("FillLateShares", shares, "ms");
        Stat("BuildDiffuseLate", field, "ms");
        Stat("BuildLate", late, "ms");
        Stat("SmoothTail (all)", smooth, "ms");
        Stat("ReadBack+SmoothTail", step, "ms");
        StatBytes("allocated / trace", bytes);

        // SmoothTail's parts on fixed synthetic inputs through a kept ResponsePool, timed alone.
        var dirs = Dirs();
        var wave = Trace(101, 0.07);
        var c = FirstOrder(wave, 201);
        var cov = Cov(301);
        var flat = Flat();
        var ear = new Vector3(0.175f, 1.7f, 0.16f);
        var noise = DiffuseLateNoise.Shared(Rate, DiffuseLateNoise.LengthFor(Rate), DiffuseBranch.Count);
        var smoothTail = new SmoothTail(Rate, Length, DiffuseBranch.Count);
        var pool = new ResponsePool();
        var shareScratch = new float[DiffuseBranch.Count];
        var mCopies = new List<double>(); var mAdd = new List<double>(); var mDir = new List<double>();
        var mShares = new List<double>(); var mField = new List<double>(); var mLate = new List<double>();
        var synBytes = new List<long>();
        for (int i = 0; i < reps + 8; i++)
        {
            pool.Reclaim();
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            long t0 = Stopwatch.GetTimestamp();
            var copies = EarlyCopies.From(flat, ear, Rate, OpenFPS.Sound.Core.AudioPhysics.SpeedOfSound);
            long t1 = Stopwatch.GetTimestamp();
            smoothTail.Add(wave, c[0], c[1], c[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                           dirs, cov, ear, 1, false, copies);
            long t2 = Stopwatch.GetTimestamp();
            var sdm = smoothTail.BuildDirectional(Block, pool);
            long t3 = Stopwatch.GetTimestamp();
            tr.FillLateShares(smoothTail.Cov, shareScratch);
            long t4 = Stopwatch.GetTimestamp();
            var ir = smoothTail.BuildDiffuseLate(noise, pool);
            long t5 = Stopwatch.GetTimestamp();
            var lt = smoothTail.BuildLate(Block, MaxPartitions, afterDirectional: true, pool);
            long t6 = Stopwatch.GetTimestamp();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - a0;
            pool.Retire(sdm, TracedReverbDsp.Started);
            pool.Retire(ir, TracedReverbDsp.Started);
            pool.Retire(lt, TracedReverbDsp.Started);
            if (i < 8) continue;
            double Ms(long a, long b) => (b - a) * 1000.0 / Stopwatch.Frequency;
            mCopies.Add(Ms(t0, t1)); mAdd.Add(Ms(t1, t2)); mDir.Add(Ms(t2, t3));
            mShares.Add(Ms(t3, t4)); mField.Add(Ms(t4, t5)); mLate.Add(Ms(t5, t6));
            synBytes.Add(allocated);
        }
        Console.WriteLine("\nSmoothTail on fixed inputs (kept ResponsePool):");
        Stat("EarlyCopies.From", mCopies, "ms");
        Stat("SmoothTail.Add", mAdd, "ms");
        Stat("BuildDirectional", mDir, "ms");
        Stat("FillLateShares", mShares, "ms");
        Stat("BuildDiffuseLate", mField, "ms");
        Stat("BuildLate", mLate, "ms");
        StatBytes("allocated / trace", synBytes);

        // LateField's read-back and answers on four fixed sources in the same room.
        using var lf = new LateField(ctx, Rate) { ProfileParts = true };
        lf.SetScene(scene);
        var listener = new Vector3(-2f, 1.5f, -1f);
        int[] ids = { 1, 2, 3, 4 };
        var sources = new Vector3[LateField.MaxSources];
        sources[0] = new(3f, 1.2f, 2f); sources[1] = new(0f, 1.0f, 3f);
        sources[2] = new(-4f, 1.4f, 3f); sources[3] = new(2f, 1.6f, -3f);
        var lfRead = new List<double>(); var lfAnswers = new List<double>(); var lfBytes = new List<long>();
        for (int i = 0; i < reps + 8; i++)
        {
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            lf.TraceInLab(listener, 1, ids, sources, ids.Length);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - a0;
            if (i < 8) continue;
            lfRead.Add(lf.LastReadBackMs); lfAnswers.Add(lf.LastPublishAnswersMs); lfBytes.Add(allocated);
        }
        Console.WriteLine($"\nLateField, {ids.Length} fixed sources:");
        Stat("ReadBack (all)", lfRead, "ms");
        Stat("PublishAnswers (all)", lfAnswers, "ms");
        Stat("PublishAnswers rest", lfAnswers.Zip(lfRead, (a, b) => a - b).ToList(), "ms");
        StatBytes("allocated / trace", lfBytes);

        return 0;
    }
}
