using System.Numerics;
using System.Reflection;
using System.Runtime.InteropServices;
using FMOD;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Fmod;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Native.SteamAudio;
using OpenFPS.Sound.Core;
using Xunit.Abstractions;
using Box = OpenFPS.Acoustics.AcousticBox;

namespace OpenFPS.Tests;

/// <summary>
/// The traced echo rigs and the other rooms' traced reverb stages run on a TailWorkers thread, a block behind
/// (OPENFPS_OFFMIX_REST, docs/RESOURCES.md section 5). Offloaded, the output is the inline output delayed by exactly
/// one FMOD block, to float rounding: the same convolution, the same decode, the same ears, on another thread. The
/// IR is held still (the tracer rests between traces), because one traced IR goes only to the first effect that
/// reads it and a new trace would change the answer under the comparison. Needs Steam Audio (SteamAudioEmbreeFact).
/// </summary>
public class OffMixRestTests
{
    private const int Rate = 48000, Block = 1024, Sub = TracedReverb.TracedFrame;
    private static readonly Quaternion Q = Quaternion.Identity;
    private readonly ITestOutputHelper _o;
    public OffMixRestTests(ITestOutputHelper o) => _o = o;

    private static SteamAudioScene Room(IntPtr ctx)
    {
        var scene = new SteamAudioScene(ctx);
        scene.Build(new List<Box>
        {
            new(new Vector3(0, -0.1f, 0), new Vector3(6, 0.2f, 8), Q, "Concrete"),
            new(new Vector3(0, 3.1f, 0), new Vector3(6, 0.2f, 8), Q, "Plaster"),
            new(new Vector3(-3.1f, 1.5f, 0), new Vector3(0.2f, 3, 8), Q, "Plaster"),
            new(new Vector3(3.1f, 1.5f, 0), new Vector3(0.2f, 3, 8), Q, "Plaster"),
            new(new Vector3(0, 1.5f, -4.1f), new Vector3(6, 3, 0.2f), Q, "Plaster"),
            new(new Vector3(0, 1.5f, 4.1f), new Vector3(6, 3, 0.2f), Q, "Plaster"),
        });
        return scene;
    }

    private static DSP_READ_CALLBACK Callback(Type processor, string method)
    {
        var m = processor.GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static) ?? throw new MissingMethodException(processor.Name, method);
        return (DSP_READ_CALLBACK)Delegate.CreateDelegate(typeof(DSP_READ_CALLBACK), m);
    }

    private static void Run(DSP_READ_CALLBACK read, FakeDsp dsp, float[] input, float[] output, int frames)
    {
        var pin = GCHandle.Alloc(input, GCHandleType.Pinned);
        var pout = GCHandle.Alloc(output, GCHandleType.Pinned);
        try
        {
            int outCh = 2;
            if (read(ref dsp.State, pin.AddrOfPinnedObject(), pout.AddrOfPinnedObject(), (uint)frames, 2, ref outCh) != RESULT.OK)
                throw new InvalidOperationException("a callback answered other than OK");
        }
        finally { pin.Free(); pout.Free(); }
    }

    /// <summary>Energy of <paramref name="diff"/> against <paramref name="reference"/>, dB.</summary>
    private static double RelativeDb(float[][] a, float[][] b, int from, int to, int shift)
    {
        double e = 0, d = 0;
        for (int blk = from; blk < to; blk++)
            for (int k = 0; k < a[blk].Length; k++)
            {
                double x = a[blk][k], y = b[blk + shift][k];
                e += x * x; d += (x - y) * (x - y);
            }
        Assert.True(e > 1e-9, "the reference should be heard");
        return 10 * Math.Log10(d / e + 1e-30);
    }

    private static TracedEchoRig MadeRig(IntPtr ctx, IntPtr hrtf, TracedEchoes echoes, int slot)
    {
        var au = new Phonon.IPLAudioSettings { samplingRate = Rate, frameSize = Block };
        int ch = echoes.TraceChannels;
        var es = new Phonon.IPLReflectionEffectSettings { type = Phonon.IPL_REFLECTIONEFFECTTYPE_CONVOLUTION, irSize = echoes.IrSize, numChannels = ch };
        Assert.Equal(Phonon.IPL_STATUS_SUCCESS, Phonon.iplReflectionEffectCreate(ctx, ref au, ref es, out IntPtr effect));
        Assert.Equal(Phonon.IPL_STATUS_SUCCESS, Phonon.iplReflectionEffectCreate(ctx, ref au, ref es, out IntPtr effectB));
        var ds = new Phonon.IPLAmbisonicsDecodeEffectSettings { speakerLayout = Phonon.StereoLayout(), hrtf = hrtf, maxOrder = echoes.TraceOrder };
        Assert.Equal(Phonon.IPL_STATUS_SUCCESS, Phonon.iplAmbisonicsDecodeEffectCreate(ctx, ref au, ref ds, out IntPtr decode));
        var rig = new TracedEchoRig
        {
            FrameSize = Block, WorkerContext = ctx, ProviderContext = ctx, Effect = effect, EffectB = effectB, Decode = decode, Hrtf = hrtf,
            Capture = new float[Block], StereoScratch = new float[Block * 2],
            AmbiScratchA = new float[Block * ch], AmbiScratchB = new float[Block * ch],
            Orientation = Phonon.ListenerFrame(Q), SampleRate = Rate, Order = echoes.TraceOrder,
        };
        Phonon.iplAudioBufferAllocate(ctx, 1, Block, ref rig.Mono);
        Phonon.iplAudioBufferAllocate(ctx, ch, Block, ref rig.Ambi);
        Phonon.iplAudioBufferAllocate(ctx, ch, Block, ref rig.AmbiB);
        Phonon.iplAudioBufferAllocate(ctx, 2, Block, ref rig.Stereo);
        rig.Echoes = echoes; rig.Slot = slot; rig.InputGain = 1f; rig.NeedsReset = true;
        return rig;
    }

    [SteamAudioEmbreeFact]
    public void AnOffloadedEchoRigPlaysTheInlineBlockOneBlockLate()
    {
        IntPtr ctx = SteamAudioForTests.EmbreeContext;
        using var scene = Room(ctx);
        // One trace, then left to rest: one IR for the comparison. A traced IR goes only to the first effect that
        // reads it, so each rig has a source of its own, side by side, traced together.
        using var echoes = new TracedEchoes(ctx, Rate, Block, order: 1, refreshMs: 3000);
        echoes.SetScene(scene);
        var at = new Vector3(1.5f, 1.2f, -2f);
        int s0 = echoes.Acquire(at), s1 = echoes.Acquire(at);
        Assert.True(s0 >= 0 && s1 >= 0);
        echoes.SetSource(s0, at); echoes.SetSource(s1, at);
        echoes.SetListener(new Vector3(0f, 1.6f, 0f));
        var au = new Phonon.IPLAudioSettings { samplingRate = Rate, frameSize = Block };
        var hs = new Phonon.IPLHRTFSettings { type = Phonon.IPL_HRTFTYPE_DEFAULT, volume = 1f, normType = Phonon.IPL_HRTFNORMTYPE_NONE };
        Assert.Equal(Phonon.IPL_STATUS_SUCCESS, Phonon.iplHRTFCreate(ctx, ref au, ref hs, out IntPtr hrtf));
        var inlineRig = MadeRig(ctx, hrtf, echoes, s0);
        var workerRig = MadeRig(ctx, hrtf, echoes, s1);
        workerRig.StartOffload();

        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (Volatile.Read(ref echoes.BankGeneration[0]) < 1 && sw.ElapsedMilliseconds < 30000) System.Threading.Thread.Sleep(20);
        Assert.True(Volatile.Read(ref echoes.BankGeneration[0]) >= 1, "the first trace never came");

        var mix = Callback(typeof(TracedEchoDsp), "MixRead");
        using var di = new FakeDsp(inlineRig);
        using var dw = new FakeDsp(workerRig);
        const int Blocks = 40;
        var silence = new float[Block * 2];
        var r = new Random(3);
        var oi = new float[Blocks][]; var ow = new float[Blocks][];
        long late = TailWorkers.Late;
        int g0 = Volatile.Read(ref echoes.BankGeneration[0]), g1 = Volatile.Read(ref echoes.BankGeneration[1]);
        for (int b = 0; b < Blocks; b++)
        {
            for (int k = 0; k < Block; k++) inlineRig.Capture[k] = workerRig.Capture[k] = b < 8 ? (float)(r.NextDouble() * 2 - 1) * 0.3f : 0f;
            inlineRig.Fresh = workerRig.Fresh = true;
            oi[b] = new float[Block * 2]; ow[b] = new float[Block * 2];
            Run(mix, di, silence, oi[b], Block);
            Run(mix, dw, silence, ow[b], Block);
            // A real-time mixer has a block's time; the test has none, so it waits.
            workerRig.Drain();
        }
        for (int blk = 0; blk < Blocks; blk += 4)
            _o.WriteLine($"block {blk}: inline {Rms(oi[blk]):E2}  offloaded {Rms(ow[blk]):E2}");
        Assert.True(g0 == Volatile.Read(ref echoes.BankGeneration[0]) && g1 == Volatile.Read(ref echoes.BankGeneration[1]),
                    "a trace landed inside the comparison");
        Assert.Equal(late, TailWorkers.Late);
        Assert.All(ow[0], v => Assert.Equal(0f, v));
        double db = RelativeDb(oi, ow, 0, Blocks - 1, 1);
        _o.WriteLine($"offloaded against inline delayed a block: {db:F1} dB");
        Assert.True(db <= -90, $"the offloaded rig differs from the inline one by {db:F1} dB");
    }

    [SteamAudioEmbreeFact]
    public void AnOffloadedReverbStagePlaysTheInlineBlockOneBlockLate()
    {
        IntPtr ctx = SteamAudioForTests.EmbreeContext;
        using var scene = Room(ctx);
        // One trace, then left alone, with two readers: each stage reads its own.
        var reverb = new TracedReverb(ctx, Rate, Sub, refreshMs: 600000);
        TracedStages? inlineStages = null, workerStages = null;
        TracedReverbState? a = null, b = null;
        try
        {
            reverb.EnsureReader(1); reverb.EnsureReader(2);
            reverb.SetListener(new Vector3(0f, 1.6f, 0f));
            reverb.SetScene(scene);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!(reverb.HasTraced(1) && reverb.HasTraced(2)) && sw.ElapsedMilliseconds < 30000) System.Threading.Thread.Sleep(20);
            Assert.True(reverb.HasTraced(1) && reverb.HasTraced(2), "the trace never came");

            int irSize = (int)(TracedReverb.DurationSeconds * Rate);
            var shape = new TracedStages.Shape(ctx, Rate, irSize, irSize / Sub + 1, Sub);
            inlineStages = new TracedStages(ctx, Block, new LabLevers { OffMixRest = false });
            workerStages = new TracedStages(ctx, Block, new LabLevers { OffMixRest = true });
            a = Made(inlineStages, shape); b = Made(workerStages, shape);
            Assert.False(a.Offload);
            Assert.True(b.Offload);
            a.Trace = reverb; a.Reader = 1; b.Trace = reverb; b.Reader = 2;
            a.Orientation = b.Orientation = Phonon.ListenerFrame(Q);

            var read = Callback(typeof(TracedReverbDsp), "Read");
            using var da = new FakeDsp(a);
            using var db = new FakeDsp(b);
            const int Blocks = 48, ResetAfter = 20;
            var r = new Random(9);
            var oa = new float[Blocks][]; var ob = new float[Blocks][];
            long late = TailWorkers.Late;
            for (int blk = 0; blk < Blocks; blk++)
            {
                var input = new float[Block * 2];
                if (blk < 14 || blk >= ResetAfter - 2) for (int k = 0; k < input.Length; k++) input[k] = (float)(r.NextDouble() * 2 - 1) * 0.2f;
                oa[blk] = new float[Block * 2]; ob[blk] = new float[Block * 2];
                Run(read, da, input, oa[blk], Block);
                Run(read, db, input, ob[blk], Block);
                // A real-time mixer has a block's time; the test has none, so it waits.
                b.Drain();
                // A guard that fires resets the stage between blocks: the offloaded one lets go of the answer in flight.
                if (blk == ResetAfter) { a.ResetAfterFault(); b.ResetAfterFault(); }
            }
            for (int blk = 0; blk < Blocks; blk += 3)
                _o.WriteLine($"block {blk}: inline {Rms(oa[blk]):E2}  offloaded {Rms(ob[blk]):E2}");
            _o.WriteLine($"bailed {a.Bailed} {b.Bailed}");
            Assert.Equal(0, a.Bailed);
            Assert.Equal(0, b.Bailed);
            Assert.Equal(late, TailWorkers.Late);
            Assert.All(ob[0], v => Assert.Equal(0f, v));
            Assert.All(ob[ResetAfter + 1], v => Assert.Equal(0f, v));    // the answer in flight was let go
            double before = RelativeDb(oa, ob, 0, ResetAfter, 1);
            _o.WriteLine($"offloaded against inline delayed a block: {before:F1} dB before the reset");
            Assert.True(before <= -90, $"before the reset: {before:F1} dB");
            // A reset effect takes no IR until the next trace gives it one (inline too): both go quiet.
            for (int blk = ResetAfter + 2; blk < Blocks; blk++) { Assert.Equal(0.0, Rms(oa[blk])); Assert.Equal(0.0, Rms(ob[blk])); }
        }
        finally
        {
            if (a != null && inlineStages != null) TracedStages.Free(a);
            if (b != null && workerStages != null) TracedStages.Free(b);
            inlineStages?.Release(); workerStages?.Release();
            reverb.Dispose();
        }
    }

    private static double Rms(float[] x) { double e = 0; foreach (var v in x) e += v * (double)v; return Math.Sqrt(e / x.Length); }

    private static TracedReverbState Made(TracedStages stages, TracedStages.Shape shape)
    {
        using (PlacementThread.Enter()) Assert.Null(stages.Take(shape));
        stages.WaitForMaking();
        TracedReverbState? st;
        using (PlacementThread.Enter()) st = stages.Take(shape);
        Assert.NotNull(st);
        return st!;
    }
}
