using System.Buffers.Binary;
using System.Numerics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Materials;
using OpenFPS.Sound.Core;

namespace OpenFPS.Tests;

/// <summary>
/// The reverb build step's outputs on fixed traces, hashed: SmoothTail.Add and every Build
/// (directional, diffuse late, late), and the raw paths TracedReverb uses (LateTailIr.Build,
/// SdmTailIr.Build, EarlyCopies.From, FillLateShares). Every later change of the build must keep
/// these bits (docs/BAKE_AND_SCHEDULE.md, the reverb read-back task).
/// </summary>
public class ReverbBuildHashTests
{
    private const int Rate = 44100;
    private const int Length = (int)(TracedReverb.DurationSeconds * Rate);
    private const int Block = TracedReverb.TracedFrame;
    private const int MaxPartitions = Length / Block + 1;
    private static readonly int MaxDirectionalPartitions = SdmTailIr.PartitionsFor(Rate, Block);
    private static readonly DiffuseLateNoise Noise = DiffuseLateNoise.Shared(Rate, DiffuseLateNoise.LengthFor(Rate), DiffuseBranch.Count);

    public ReverbBuildHashTests() { AcousticRegistry.Initialize(); }

    private static Vector3[] Dirs()
    {
        var d = new Vector3[DiffuseBranch.Count];
        for (int i = 0; i < d.Length; i++) d[i] = DiffuseTail.Direction(i);
        return d;
    }

    private static float[] Trace(int seed, double decaySeconds, float gain = 1f, bool quietEnd = false)
    {
        var r = new Random(seed); var w = new float[Length];
        for (int i = 0; i < Length; i++)
        {
            double g = Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
            double e = Math.Exp(-i / (decaySeconds * Rate));
            if (quietEnd && i > 0.15 * Rate) e = 0;
            w[i] = (float)(g * gain * e);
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

    private sealed class Hash
    {
        private readonly IncrementalHash _h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        public Hash Add(long v)
        {
            Span<byte> b = stackalloc byte[8];
            BinaryPrimitives.WriteInt64LittleEndian(b, v);
            _h.AppendData(b);
            return this;
        }
        public Hash Add(bool v) => Add(v ? 1 : 0);
        public Hash Add(float[]? a)
        {
            if (a == null) return Add(-1);
            Add(a.Length);
            _h.AppendData(MemoryMarshal.AsBytes(a.AsSpan()));
            return this;
        }
        public Hash Add(double[]? a)
        {
            if (a == null) return Add(-1);
            Add(a.Length);
            _h.AppendData(MemoryMarshal.AsBytes(a.AsSpan()));
            return this;
        }
        public Hash AddLate(LateTailIr ir)
        {
            Add(ir.Block).Add(ir.Bins).Add(ir.Partitions).Add(BitConverter.DoubleToInt64Bits(ir.Energy));
            Add(ir.LongBlock).Add(ir.LongBins).Add(ir.LongPartitions);
            int n = ir.Partitions * ir.Bins;
            Add(ir.Re.AsSpan(0, n).ToArray());
            Add(ir.Im.AsSpan(0, n).ToArray());
            int ln = ir.LongPartitions * ir.LongBins;
            Add(ir.LongRe.AsSpan(0, ln).ToArray());
            Add(ir.LongIm.AsSpan(0, ln).ToArray());
            return this;
        }
        public string Finish() => Convert.ToHexString(_h.GetHashAndReset()).ToLowerInvariant();
    }

    private static string HashLate(LateTailIr ir) => new Hash().AddLate(ir).Finish();

    private static string HashSdmParts(SdmTailIr sdm)
    {
        var h = new Hash();
        h.Add(sdm.Block).Add(sdm.MaxPartitions).Add(sdm.PerDirection.Length);
        h.Add(sdm.Share);
        foreach (var p in sdm.PerDirection)
        {
            h.Add(p != null);
            if (p != null) h.AddLate(p);
        }
        return h.Finish();
    }

    private static string HashDiffuse(DiffuseLateIr ir)
    {
        var h = new Hash();
        h.Add(ir.Partitions).Add(ir.Bins).Add(BitConverter.DoubleToInt64Bits(ir.Energy));
        int n = ir.Partitions * ir.Bins, c = SmoothTail.Bands * ir.Partitions;
        h.Add(ir.A0.AsSpan(0, n).ToArray()).Add(ir.A1.AsSpan(0, n).ToArray());
        h.Add(ir.C0.AsSpan(0, c).ToArray()).Add(ir.C1.AsSpan(0, c).ToArray());
        return h.Finish();
    }

    private static string HashCopies(EarlyCopies c)
    {
        var h = new Hash();
        h.Add(c.FirstArrival).Add(c.Copies.Count);
        foreach (var (sample, band) in c.Copies) h.Add(sample).Add(band);
        h.Add(c.Total());
        return h.Finish();
    }

    private static string HashSmooth(SmoothTail s)
    {
        var h = new Hash();
        for (int b = 0; b < SmoothTail.Bands; b++)
            for (int f = 0; f < s.Frames; f++) h.Add(BitConverter.DoubleToInt64Bits(s.OmniEnergy(b, f)));
        for (int g = 0; g < SmoothTail.Groups; g++)
            for (int seg = 0; seg < SmoothTail.Segments; seg++)
                for (int d = 0; d < s.DirCount; d++) h.Add(BitConverter.DoubleToInt64Bits(s.Share(g, seg, d)));
        h.Add(s.Cov).Add(s.LastTook).Add(s.LastCopies);
        h.Add(s.Start).Add(s.Resets).Add(s.Rejected).Add(BitConverter.DoubleToInt64Bits(s.LastWeight));
        return h.Finish();
    }

    /// <summary>TracedReverb.FillLateShares with fixed sphere gains (the calibrated sphere needs Steam Audio).</summary>
    private static void FillLateShares(double[] cov, float[] into)
    {
        var tr = (TracedReverb)RuntimeHelpers.GetUninitializedObject(typeof(TracedReverb));
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        int k = DiffuseBranch.Count, ch = TracedReverb.Channels;
        var dg = new float[k, ch];
        for (int d = 0; d < k; d++)
            for (int c = 0; c < ch; c++) dg[d, c] = (((d * 7 + c * 3) % 11) - 5) * 0.1f;
        var pw = new float[ch];
        for (int c = 0; c < ch; c++) pw[c] = 0.5f + 0.01f * c;
        typeof(TracedReverb).GetField("_dirGains", flags)!.SetValue(tr, dg);
        typeof(TracedReverb).GetField("_chanPower", flags)!.SetValue(tr, pw);
        typeof(TracedReverb).GetMethod("FillLateShares", flags)!.Invoke(tr, new object[] { cov, into });
    }

    private static string HashLateShares(double[] cov)
    {
        var into = new float[DiffuseBranch.Count];
        FillLateShares(cov, into);
        return new Hash().Add(into).Finish();
    }

    private static void AddScenario(SortedDictionary<string, string> hashes, string name, SmoothTail s, bool directional, bool withField = true)
    {
        hashes[name + ".smooth"] = HashSmooth(s);
        if (directional)
        {
            var sdm = s.BuildDirectional(Block);
            hashes[name + ".directional"] = HashSdmParts(sdm);
            FillLateShares(s.Cov, sdm.LateShare);
            hashes[name + ".lateShare"] = new Hash().Add(sdm.LateShare).Finish();
            hashes[name + ".late.after"] = HashLate(s.BuildLate(Block, MaxPartitions, true));
            hashes[name + ".late.before"] = HashLate(s.BuildLate(Block, MaxPartitions, false));
        }
        else
        {
            hashes[name + ".late.before"] = HashLate(s.BuildLate(Block, MaxPartitions, false));
        }
        if (withField) hashes[name + ".field"] = HashDiffuse(s.BuildDiffuseLate(Noise));
    }

    private static SortedDictionary<string, string> Capture()
    {
        var h = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var dirs = Dirs();
        var ear = new Vector3(0.175f, 1.7f, 0.16f);
        var copies = EarlyCopies.From(Flat(), ear, Rate, AudioPhysics.SpeedOfSound);
        Assert.NotNull(copies);
        h["earlyCopies"] = HashCopies(copies!);

        var smallW = Trace(101, 0.07);
        var smallC = FirstOrder(smallW, 201);
        var smallCov = Cov(301);

        // A small closed room, with the early copies the placed voices already carry.
        {
            var s = new SmoothTail(Rate, Length, DiffuseBranch.Count);
            s.Add(smallW, smallC[0], smallC[1], smallC[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, smallCov, ear, 1, false, copies);
            AddScenario(h, "small", s, directional: true);
        }

        // A long hall: the fitted decay carries the field past the two-second trace.
        {
            var w = Trace(102, 0.9);
            var c = FirstOrder(w, 202);
            var s = new SmoothTail(Rate, Length, DiffuseBranch.Count);
            s.Add(w, c[0], c[1], c[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, Cov(302), new Vector3(3f, 0f, 2f), 2, false, null);
            AddScenario(h, "hall", s, directional: true);
        }

        // Outdoors: a quick, weak tail with nothing after 150 ms.
        {
            var w = Trace(103, 0.015f, 0.05f, quietEnd: true);
            var c = FirstOrder(w, 203);
            var s = new SmoothTail(Rate, Length, DiffuseBranch.Count);
            s.Add(w, c[0], c[1], c[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, Cov(303), new Vector3(10f, 0f, 10f), 3, false, null);
            AddScenario(h, "outdoors", s, directional: true);
        }

        // Directions asked for but no first-order channels: even shares, no direction of arrival.
        {
            var s = new SmoothTail(Rate, Length, DiffuseBranch.Count);
            s.Add(smallW, null, null, null, Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, Cov(304), new Vector3(0f, 0f, 0f), 4, false, null);
            AddScenario(h, "noC", s, directional: true);
        }

        // No directions at all: the one-channel late tail only.
        {
            var s = new SmoothTail(Rate, Length, 0);
            s.Add(smallW, null, null, null, Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  null, Cov(305), new Vector3(0f, 0f, 0f), 5, false, null);
            AddScenario(h, "omniOnly", s, directional: false);
        }

        // A second trace within half a metre averages with the first (weight 0.25).
        {
            var w2 = Trace(104, 0.07, 0.9f);
            var c2 = FirstOrder(w2, 204);
            var s = new SmoothTail(Rate, Length, DiffuseBranch.Count);
            s.Add(smallW, smallC[0], smallC[1], smallC[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, smallCov, Vector3.Zero, 6, false, null);
            s.Add(w2, c2[0], c2[1], c2[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, Cov(306), new Vector3(0.2f, 0f, 0f), 6, false, null);
            Assert.Equal(SmoothTail.StillWeight, s.LastWeight, 6);
            AddScenario(h, "average", s, directional: true);
        }

        // More than a metre away starts the average again.
        {
            var w2 = Trace(105, 0.07, 0.8f);
            var c2 = FirstOrder(w2, 205);
            var s = new SmoothTail(Rate, Length, DiffuseBranch.Count);
            s.Add(smallW, smallC[0], smallC[1], smallC[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, smallCov, Vector3.Zero, 7, false, null);
            s.Add(w2, c2[0], c2[1], c2[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX,
                  dirs, Cov(307), new Vector3(2f, 0f, 0f), 7, false, null);
            Assert.Equal(1.0, s.LastWeight);
            AddScenario(h, "moved", s, directional: true);
        }

        // The raw responses TracedReverb and TracedReverb raw-tail path build (LateTailIr.Build, SdmTailIr.Build).
        h["raw.late.noFade"] = HashLate(LateTailIr.Build(smallW, Rate, Block, MaxPartitions));
        h["raw.late.fade"] = HashLate(LateTailIr.Build(smallW, Rate, Block, MaxPartitions, SdmTailIr.EndFadeStart, SdmTailIr.EndFadeEnd));
        var rawSdm = SdmTailIr.Build(smallW, smallC[0], smallC[1], smallC[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX, dirs, Rate, Block);
        FillLateShares(smallCov, rawSdm.LateShare);
        h["raw.sdm"] = HashSdmParts(rawSdm);
        h["raw.sdm.lateShare"] = new Hash().Add(rawSdm.LateShare).Finish();

        // FillLateShares itself, including the zero-energy fallback.
        h["fillLateShares"] = HashLateShares(smallCov);
        var zeroCov = new double[TracedReverb.Channels];
        h["fillLateShares.zero"] = HashLateShares(zeroCov);
        return h;
    }

    private const string ExpectedHashes = """
average.directional=9cc30e84e4b4cbeb0c45c17d9b944aacb2f396e9e9ec4e0be5b4d19a417ea789
average.field=c8cb1befafcdfe77e84c43edc3060b9c962016adab6d866ec5a097f022be6e93
average.late.after=63025bf9419873ccae9d57faba011056cb415bd3fec10139723022a469218ea7
average.late.before=d67cff72bbcdc5f89dd9b36cc51717b32ea92a14dd6ff84d51beeccdebf2abb9
average.lateShare=d6110c17eeec49785ea9ccdc8dc6f864ae4e6f839fdfd5896b6efc0f25abfa6e
average.smooth=ed1e0663f39bec3c7c316c194df30a06b61a17f2a0b53f65b98167bd2a0b035b
earlyCopies=1a0c9e0f2925958c8ffcd9cb1349a78bbcb85790ee31ea74e85a497ba34689e9
fillLateShares=9afda17155efcd4af2accdfe60335db36c68fef85f81a3de80899e4467034d08
fillLateShares.zero=b52b2bc05579ba1967b423d481ca4ea61c65819771b1b4644cded0127ffb5bd2
hall.directional=83274f835b27b78e8df62354004d94af47d3bdc197e916ee3d652f3369203fef
hall.field=16c93a5361f70dd3c3c36c1eb49185536b7b44984f89a7529318da1e9e0ae732
hall.late.after=b55fd70e947309d902717e00d480da2e28ce77230273c42ec6eed35462ef4e76
hall.late.before=51104b4f8b3eea7d8447c4712677c979c791c72da2448209f0804558249fed2a
hall.lateShare=1b34076ebd154d24aaaf4c3465bee849752554256ae82047a1606108e364344f
hall.smooth=8ff8d5df4e34121b5e89f33ec8d5fe8d3f96d934e03a69e945687b7e69572161
moved.directional=173a72a8ddcda2cfc73fac5b78f7eac8482ce2cdf23fe3c499a2d468ef32b97a
moved.field=86af3678e47d71b85429c3ce28203a5c42f463bf5f6a3120dff85cfaf8b2b254
moved.late.after=6d094fcb034e541c4c659c18a0a1e088b766b8e3d11b17bf04efac364812212e
moved.late.before=a802b04eb3993a5922814033a617c5b39a879be3997f7d79f18dbc7cb978b402
moved.lateShare=9ef7d65d4fc1b43f44687d5c80b33b13a32158e07915483da11d94063ea7622f
moved.smooth=4f11a42d4b88cd4e61ac2d0ba6e5e7e4bda8786a3b7a96363545f4aa5ac91054
noC.directional=b7090c0d90eb128d2cd53e5bea4b09d700db1c866065cd77a52fb7d70faefa00
noC.field=52288d9a5e6031a728e67af50dc4a1c64916193cdb0642d3609d2c0a7ac16c0e
noC.late.after=fa5114beaf3927cf2fcef3fd8da742ec11d804b6692b3603120b6a88d5f447c4
noC.late.before=a4bd1fa47889d896649b7ee251fc3fc09f1047606040220b6a6d73fcbc1ecc4c
noC.lateShare=d9b90514f4dbd67a26028fd750b575dc000bd4332dd697ea67add3ed84020e2b
noC.smooth=99a591a9881676e29f12cff90d1cf59895a4daf002fa15c7f64ce6567534b3bd
omniOnly.field=52288d9a5e6031a728e67af50dc4a1c64916193cdb0642d3609d2c0a7ac16c0e
omniOnly.late.before=a4bd1fa47889d896649b7ee251fc3fc09f1047606040220b6a6d73fcbc1ecc4c
omniOnly.smooth=7c73a2d96d662f7eed229511036823c2847ce8aa35289ee2be13013a8bcb9644
outdoors.directional=b8f2cac504aafd25c0b07b1110be22e46a09280e9635f9fa039fbf4a70c2397a
outdoors.field=fcb30b4ca5da051e760f261362bbc04b3efa9811d9a05ccec360c8cb1267f609
outdoors.late.after=7ecc35bde7cc988dbbc90754d307ad2649f062a524d8a1ddac62c14cb6f48016
outdoors.late.before=479123bd307659e2fc39e7832e0ef2c0416f8b0f32afa2cd7d95db893d3fbf70
outdoors.lateShare=738760d744ec0a7775c9daf99d5972a3220b88a4a9375ec54e1efeb74739a5a2
outdoors.smooth=41fcf9ebe75dedec09e2206f29b1965f0747953fc2208a2bb35c92d9dff53b52
raw.late.fade=814a4f647bc09776f81b939d1bc484f654d979acf1959f3d8d1a2f8d5f54f513
raw.late.noFade=ff3468fefb600091154d55f59c0c94f7c3cb031c781f2b34014bc873250ade96
raw.sdm=b2772116d241deb67f63364e3f43c4af6fa522d3409dcfdead45c70d8b0312fd
raw.sdm.lateShare=9afda17155efcd4af2accdfe60335db36c68fef85f81a3de80899e4467034d08
small.directional=a760b25ed79dee801c71723878d81067a1a3e3dad09b76ad80e07f9b3d275b5a
small.field=52288d9a5e6031a728e67af50dc4a1c64916193cdb0642d3609d2c0a7ac16c0e
small.late.after=fa5114beaf3927cf2fcef3fd8da742ec11d804b6692b3603120b6a88d5f447c4
small.late.before=db6e46bab63a8006ef1d18570bee7d1ab6438cfc96fb4b537a0770fe2b3534e1
small.lateShare=9afda17155efcd4af2accdfe60335db36c68fef85f81a3de80899e4467034d08
small.smooth=1ec3112586c556429509593e3aa846c04410e25d09191f73ce97398c1c52bf47
""";

    [Fact]
    public void TheBuildStepGivesTheSameBits()
    {
        var actual = Capture();
        var text = string.Join("\n", actual.Select(kv => $"{kv.Key}={kv.Value}"));
        Assert.True(text == ExpectedHashes, "the reverb build hashes changed:\n" + text);
    }
}
