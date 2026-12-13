using System.Numerics;
using OpenFPS.Audio.SteamAudio;

namespace OpenFPS.Tests;

/// <summary>
/// The traced reverb's responses are rebuilt in the same arrays once no reader can still hold them
/// (ResponsePool): the same traces must build the same samples, to the bit, as fresh responses, with
/// the same shapes, and a response a convolver still holds must not be pooled.
/// </summary>
public class ResponsePoolTests
{
    private const int Rate = 48000, Block = 256, LongBlock = SdmTailIr.LongBlock;
    private const int MaxLate = 4000 / Block;
    private static readonly int MaxPartitions = SdmTailIr.PartitionsFor(Rate, Block);

    private static float[] Noise(int n, int seed)
    {
        var r = new Random(seed); var x = new float[n];
        for (int i = 0; i < n; i++) x[i] = (float)(r.NextDouble() * 2 - 1);
        return x;
    }

    /// <summary>A decaying noise tail, longer or shorter to move the 70 dB cut from trace to trace.</summary>
    private static float[] Tail(int seed, double decaySeconds, int length = Rate)
    {
        var x = Noise(length, seed);
        for (int i = 0; i < x.Length; i++) x[i] *= MathF.Exp(-i / (float)(decaySeconds * Rate));
        return x;
    }

    private static void SameLate(LateTailIr fresh, LateTailIr recycled)
    {
        Assert.Equal(fresh.Block, recycled.Block);
        Assert.Equal(fresh.Partitions, recycled.Partitions);
        Assert.Equal(fresh.LongBlock, recycled.LongBlock);
        Assert.Equal(fresh.LongPartitions, recycled.LongPartitions);
        Assert.Equal(fresh.Energy, recycled.Energy);
        int n = fresh.Partitions * fresh.Bins;
        for (int i = 0; i < n; i++)
        {
            Assert.Equal(fresh.Re[i], recycled.Re[i]);
            Assert.Equal(fresh.Im[i], recycled.Im[i]);
        }
        int ln = fresh.LongPartitions * fresh.LongBins;
        for (int i = 0; i < ln; i++)
        {
            Assert.Equal(fresh.LongRe[i], recycled.LongRe[i]);
            Assert.Equal(fresh.LongIm[i], recycled.LongIm[i]);
        }
    }

    private static void SameParts(SdmTailIr fresh, SdmTailIr recycled)
    {
        Assert.Equal(fresh.PerDirection.Length, recycled.PerDirection.Length);
        for (int d = 0; d < fresh.PerDirection.Length; d++)
        {
            Assert.Equal(fresh.Share[d], recycled.Share[d]);
            Assert.Equal(fresh.PerDirection[d] == null, recycled.PerDirection[d] == null);
            if (fresh.PerDirection[d] is { } a && recycled.PerDirection[d] is { } b) SameLate(a, b);
        }
    }

    private static void SameDiffuse(DiffuseLateIr fresh, DiffuseLateIr recycled)
    {
        Assert.Same(fresh.Noise, recycled.Noise);
        Assert.Equal(fresh.Partitions, recycled.Partitions);
        Assert.Equal(fresh.Energy, recycled.Energy);
        int n = fresh.Partitions * fresh.Bins;
        for (int i = 0; i < n; i++) { Assert.Equal(fresh.A0[i], recycled.A0[i]); Assert.Equal(fresh.A1[i], recycled.A1[i]); }
        int c = SmoothTail.Bands * fresh.Partitions;
        for (int i = 0; i < c; i++) { Assert.Equal(fresh.C0[i], recycled.C0[i]); Assert.Equal(fresh.C1[i], recycled.C1[i]); }
    }

    /// <summary>Reclaims until the pool has taken a retired response back (a mixer callback must pass).</summary>
    private static void WaitFor(ResponsePool pool, Func<bool> pooled)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (!pooled() && sw.ElapsedMilliseconds < 5000) { pool.Reclaim(); Thread.Sleep(1); }
        Assert.True(pooled(), "the retired response was never pooled");
    }

    [Fact]
    public void LateResponsesAreTheSameRecycledOrFresh()
    {
        var pool = new ResponsePool();
        // Shapes from about 20 ms to two seconds: the partition count and the two-level split move.
        var decays = new[] { 0.02, 0.06, 0.15, 0.4, 0.9, 0.2, 0.05, 0.7 };
        var first = new List<LateTailIr>();
        for (int k = 0; k < decays.Length; k++)
        {
            var x = Tail(100 + k, decays[k]);
            var fresh = LateTailIr.FromWindowed(x, Block, MaxLate);
            var recycled = LateTailIr.FromWindowed(x, Block, MaxLate, 0, pool);
            SameLate(fresh, recycled);
            pool.Retire(recycled, TracedReverbDsp.Started);
            first.Add(recycled);
            WaitFor(pool, () => pool.FreeLateCount > 0);
        }
        // Once a shape has been seen, the same object is handed out again and fully rewritten.
        var again = Tail(999, 0.3);
        var reused = LateTailIr.FromWindowed(again, Block, MaxLate, 0, pool);
        Assert.Contains(first, r => ReferenceEquals(r, reused));
        SameLate(LateTailIr.FromWindowed(again, Block, MaxLate), reused);
    }

    [Fact]
    public void DirectionalResponsesAreTheSameRecycledOrFresh()
    {
        var pool = new ResponsePool();
        var rng = new Random(7);
        int k = DiffuseBranch.Count;
        int max = MaxPartitions * Block;
        var seen = new List<SdmTailIr>();
        for (int n = 0; n < 6; n++)
        {
            // Parts of every shape, with both the two-level and the one-level split.
            int longBlock = n % 2 == 0 ? LongBlock : 0;
            var parts = new float[k][];
            for (int d = 0; d < k; d++)
            {
                int len = d % 4 == 0 ? max : rng.Next(Block, max + 1);
                parts[d] = new float[max];
                for (int i = 0; i < len; i++) parts[d][i] = (float)((rng.NextDouble() * 2 - 1) * Math.Exp(-i / (0.1 * Rate)) * 0.05);
            }
            var fresh = SdmTailIr.FromParts(parts, Block, MaxPartitions, longBlock);
            var recycled = SdmTailIr.FromParts(parts, Block, MaxPartitions, longBlock, pool);
            SameParts(fresh, recycled);
            pool.Retire(recycled, TracedReverbDsp.Started);
            seen.Add(recycled);
            WaitFor(pool, () => pool.FreeSdmCount > 0);
        }
        Assert.All(seen.Skip(1), s => Assert.Same(seen[0], s));
        Assert.Equal(k, pool.FreeLateCount);
    }

    [Fact]
    public void TheLateFieldsAreTheSameRecycledOrFresh()
    {
        int length = (int)(1.2 * Rate);
        var noise = DiffuseLateNoise.Shared(Rate, 2 * Rate, DiffuseBranch.Count);
        var one = new SmoothTail(Rate, length, DiffuseBranch.Count);
        var two = new SmoothTail(Rate, length, DiffuseBranch.Count);
        foreach (var s in new[] { one, two })
        {
            var w = Tail(11, 0.5, length);
            var r = new Random(12);
            var c = Enumerable.Range(0, 3).Select(_ => w.Select(v => v * (float)(r.NextDouble() * 2 - 1) * 0.3f).ToArray()).ToArray();
            var dirs = Enumerable.Range(0, DiffuseBranch.Count).Select(DiffuseTail.Direction).ToArray();
            s.Add(w, c[0], c[1], c[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX, dirs, null, Vector3.Zero, 1, false);
        }
        var pool = new ResponsePool();
        var fresh = one.BuildDiffuseLate(noise);
        var recycled = two.BuildDiffuseLate(noise, pool);
        SameDiffuse(fresh, recycled);
        pool.Retire(recycled, TracedReverbDsp.Started);
        WaitFor(pool, () => pool.FreeDiffuseCount > 0);
        var again = two.BuildDiffuseLate(noise, pool);
        Assert.Same(recycled, again);
        SameDiffuse(fresh, again);
    }

    /// <summary>The convolver holds a response through the block it swaps, and lets it go after;
    /// the pool then has it again. Mixer thread only (the lab's one thread), as in the game.</summary>
    [Fact]
    public void AHeldResponseIsNotPooledUntilTheSwapBlockHasFinished()
    {
        var pool = new ResponsePool();
        var a = LateTailIr.FromWindowed(Tail(21, 0.4), Block, MaxLate, 0, pool);
        var b = LateTailIr.FromWindowed(Tail(22, 0.6), Block, MaxLate, 0, pool);
        var conv = new LateTailConvolver(Block, MaxLate);
        var x = Noise(Block, 23); var y = new float[Block];
        conv.SetIr(a);
        conv.Process(x, y);
        Assert.Equal(2, a.Holds);   // the current and the next
        conv.SetIr(b);
        conv.Process(x, y);          // the swap block: both play, the old is let go after
        Assert.Equal(0, a.Holds);
        Assert.Equal(2, b.Holds);    // the current and the next
        pool.Retire(a, TracedReverbDsp.Started);
        WaitFor(pool, () => pool.FreeLateCount > 0);
        Assert.Same(a, pool.TakeLate(Block));
    }

    [Fact]
    public void AHeldFieldIsNotPooledUntilTheWorkerHasAnswered()
    {
        var noise = DiffuseLateNoise.Shared(Rate, 2 * Rate, DiffuseBranch.Count);
        var pool = new ResponsePool();
        var s = new SmoothTail(Rate, (int)(1.2 * Rate), DiffuseBranch.Count);
        var w = Tail(31, 0.5, (int)(1.2 * Rate));
        var r = new Random(32);
        var c = Enumerable.Range(0, 3).Select(_ => w.Select(v => v * (float)(r.NextDouble() * 2 - 1) * 0.3f).ToArray()).ToArray();
        var dirs = Enumerable.Range(0, DiffuseBranch.Count).Select(DiffuseTail.Direction).ToArray();
        s.Add(w, c[0], c[1], c[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX, dirs, null, Vector3.Zero, 1, false);
        var a = s.BuildDiffuseLate(noise, pool);
        var b = s.BuildDiffuseLate(noise, pool);
        var conv = new DiffuseLateConvolver(Block, noise.Partitions, DiffuseBranch.Count, noise.Start, offload: true);
        var outs = Enumerable.Range(0, DiffuseBranch.Count).Select(_ => new float[Block]).ToArray();
        var x = Noise(Block, 33);
        conv.Set(a);
        for (int i = 0; i < 20; i++) conv.Process(x, outs);   // most of a field block
        Assert.True(a.Holds > 0);
        conv.Set(b);
        for (int i = 0; i < 2 * DiffuseLateNoise.Block / Block; i++) { conv.Process(x, outs); conv.Drain(); }
        Assert.Equal(0, a.Holds);
        Assert.True(b.Holds > 0);
        pool.Retire(a, TracedReverbDsp.Started);
        WaitFor(pool, () => pool.FreeDiffuseCount > 0);
    }

    /// <summary>A fade reads the field it takes over to for a whole block, across several mixer pieces;
    /// a newer field set meanwhile must not let the pool have it back before the fade is done.</summary>
    [Fact]
    public void AFieldBeingFadedToIsHeldWhenANewerOneArrives()
    {
        var noise = DiffuseLateNoise.Shared(Rate, 2 * Rate, DiffuseBranch.Count);
        var pool = new ResponsePool();
        var s = new SmoothTail(Rate, (int)(1.2 * Rate), DiffuseBranch.Count);
        var w = Tail(41, 0.5, (int)(1.2 * Rate));
        var r = new Random(42);
        var c = Enumerable.Range(0, 3).Select(_ => w.Select(v => v * (float)(r.NextDouble() * 2 - 1) * 0.3f).ToArray()).ToArray();
        var dirs = Enumerable.Range(0, DiffuseBranch.Count).Select(DiffuseTail.Direction).ToArray();
        s.Add(w, c[0], c[1], c[2], Vector3.UnitY, Vector3.UnitZ, Vector3.UnitX, dirs, null, Vector3.Zero, 1, false);
        var a = s.BuildDiffuseLate(noise, pool);
        var b = s.BuildDiffuseLate(noise, pool);
        var third = s.BuildDiffuseLate(noise, pool);
        var conv = new DiffuseLateConvolver(Block, noise.Partitions, DiffuseBranch.Count, noise.Start);
        var outs = Enumerable.Range(0, DiffuseBranch.Count).Select(_ => new float[Block]).ToArray();
        var x = Noise(Block, 43);
        int pieces = DiffuseLateNoise.Block / Block;
        conv.Set(a);
        for (int i = 0; i < pieces; i++) conv.Process(x, outs);       // a plays
        conv.Set(b);
        for (int i = 0; i < pieces; i++) conv.Process(x, outs);       // the block fading a to b is planned
        conv.Process(x, outs);
        conv.Set(third);                                               // mid-fade: b is still read
        Assert.True(b.Holds > 0);
        Assert.True(a.Holds > 0);
        for (int i = 1; i < 2 * pieces; i++) conv.Process(x, outs);
        Assert.Equal(0, a.Holds);
        conv.LetGo();
        Assert.Equal(0, b.Holds);
        Assert.Equal(0, third.Holds);
    }
}
