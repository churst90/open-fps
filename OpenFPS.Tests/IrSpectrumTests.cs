using System.Numerics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Native.SteamAudio;
using Box = OpenFPS.Acoustics.AcousticBox;

namespace OpenFPS.Tests;

/// <summary>
/// The direct read of the simulator's result (IrSpectrum) goes through offsets Steam Audio does not document, so
/// a library update that moves them must fail here and not in the game. A small room is traced, and each trace's
/// handle is read both ways (the direct read and the private convolution): they must agree within 1e-5 of the omni
/// peak, in the tail's channels and its late covariance. Opt-in with OPENFPS_STEAMAUDIO_TESTS=DIR (the lib/ folder)
/// like the other Steam Audio tests.
/// </summary>
public class IrSpectrumTests
{
    private static readonly Quaternion Q = Quaternion.Identity;

    private static List<Box> Room() => new()
    {
        new(new Vector3(0, -0.1f, 0), new Vector3(12, 0.2f, 9), Q, "Concrete"),
        new(new Vector3(0, 3.1f, 0), new Vector3(12, 0.2f, 9), Q, "Concrete"),
        new(new Vector3(-6, 1.5f, 0), new Vector3(0.3f, 3f, 9), Q, "Brick"),
        new(new Vector3(6, 1.5f, 0), new Vector3(0.3f, 3f, 9), Q, "Wood"),
        new(new Vector3(0, 1.5f, -4.5f), new Vector3(12, 3f, 0.3f), Q, "Concrete"),
        new(new Vector3(0, 1.5f, 4.5f), new Vector3(12, 3f, 0.3f), Q, "Brick"),
    };

    [SteamAudioEmbreeFact]
    public void TheLoadedLibraryIsTheOneTheDirectReadWasTestedOn()
    {
        _ = SteamAudioForTests.EmbreeContext;
        Assert.True(IrSpectrum.Allowed, "libphonon.so is not the build the direct read was tested against: re-check the layout in IrSpectrum, then update its hash.");
    }

    [SteamAudioEmbreeFact]
    public void TracedReverbReadsTheSameBothWays()
    {
        IntPtr ctx = SteamAudioForTests.EmbreeContext;
        using var scene = new SteamAudioScene(ctx);
        scene.Build(Room());
        const int Rate = 48000;
        using var tr = new TracedReverb(ctx, Rate, rays: 2048, numThreads: 1) { ExtractLate = true, Manual = true, LabCheckBoth = true };
        var cap = new float[TracedReverb.Channels][];
        for (int c = 0; c < cap.Length; c++) cap[c] = new float[(int)(TracedReverb.DurationSeconds * Rate)];
        tr.CaptureChannels = cap;
        tr.SetScene(scene);
        foreach (var ear in new[] { new Vector3(-2, 1.5f, -1), new Vector3(3, 1.5f, 2), new Vector3(0, 1.2f, 0) })
        {
            Assert.NotNull(tr.TraceAt(ear));
            Assert.NotNull(tr.LabDirect);
            Assert.True(cap[0].Any(x => x != 0f), $"the trace heard nothing at {ear} (direct {tr.LabDirect![0].Any(x => x != 0f)}, readback {tr.LastReadBack?.Any(x => x != 0f)})");
        }
        Assert.True(IrSpectrum.Allowed, "the checked read turned the direct read off");
        Assert.True(tr.LabCheckWorst <= IrSpectrum.Tolerance, $"the two reads differ by {tr.LabCheckWorst:G3} of the omni peak");
    }

    [SteamAudioEmbreeFact]
    public void LateFieldReadsTheSameBothWays()
    {
        IntPtr ctx = SteamAudioForTests.EmbreeContext;
        using var scene = new SteamAudioScene(ctx);
        scene.Build(Room());
        using var lf = new LateField(ctx) { LabCheckBoth = true };
        lf.SetScene(scene);
        lf.Want(new Vector3(-2, 1.5f, -1), 0, new[] { 1, 2 }, new[] { new Vector3(3, 1.2f, 2), new Vector3(0, 1.0f, 3) });
        for (int t = 0; t < 300 && lf.Runs < 2; t++) Thread.Sleep(100);
        Assert.True(lf.LabReads > 0, "no source was read");
        Assert.True(IrSpectrum.Allowed, "the checked read turned the direct read off");
        Assert.True(lf.LabMaxRel <= IrSpectrum.Tolerance, $"the two reads differ by {lf.LabMaxRel:G3} of the omni peak");
    }

    /// <summary>The handle's buffer moves on to the newest trace only when an effect applies it (2d93a883 read it
    /// directly and every room played the first trace's tail): a trace from somewhere else, read directly after
    /// others were, is that trace's and not the one before.</summary>
    [SteamAudioEmbreeFact]
    public void TracedReverbDirectReadFollowsTheListenerToAnotherPlace()
    {
        IntPtr ctx = SteamAudioForTests.EmbreeContext;
        using var scene = new SteamAudioScene(ctx);
        scene.Build(Room());
        using var tr = new TracedReverb(ctx, 48000, rays: 2048, numThreads: 1) { ExtractLate = true, Manual = true };
        tr.SetScene(scene);
        double Energy(float[] w) => w.Sum(x => (double)x * x);
        double room = 0;
        foreach (var ear in new[] { new Vector3(0, 1.2f, 0), new Vector3(-2, 1.5f, -1), new Vector3(1, 1.5f, 1), new Vector3(2, 1.2f, -2) })
            room = Energy(tr.TraceAt(ear)!);
        // The street: a floor and nothing else. Read directly and never convolved, a trace stayed on the one the session
        // began with (the handle's reader moves only when an effect applies it), so the street played the room's tail.
        using var street = new SteamAudioScene(ctx);
        street.Build(new List<Box> { new(new Vector3(0, -0.1f, 0), new Vector3(200, 0.2f, 200), Q, "Concrete") });
        tr.SetScene(street);
        double open = Energy(tr.TraceAt(new Vector3(3, 1.5f, 2))!);
        Assert.True(open < 0.5 * room, $"the trace in the open field read {open:G3} against the room's {room:G3}: a result left over from the room");
        Assert.True(IrSpectrum.Allowed, "the direct read turned itself off");
    }

    [SteamAudioEmbreeFact]
    public void LateFieldDirectReadFollowsTheSourcesToAnotherPlace()
    {
        IntPtr ctx = SteamAudioForTests.EmbreeContext;
        using var scene = new SteamAudioScene(ctx);
        scene.Build(Room());
        using var lf = new LateField(ctx);
        lf.SetScene(scene);
        void Wait(int runs) { for (int t = 0; t < 300 && lf.Runs < runs; t++) Thread.Sleep(100); }
        lf.Want(new Vector3(-2, 1.5f, -1), 0, new[] { 1 }, new[] { new Vector3(3, 1.2f, 2) });
        Wait(4);
        Assert.True(lf.TryGet(1, out var room), "no answer in the room");
        // The street: a floor and nothing else. Read directly and never convolved, a source stayed on the first result
        // of the session (the handle's reader moves only when an effect applies it).
        using var street = new SteamAudioScene(ctx);
        street.Build(new List<Box> { new(new Vector3(0, -0.1f, 0), new Vector3(200, 0.2f, 200), Q, "Concrete") });
        lf.SetScene(street);
        lf.Want(new Vector3(3, 1.5f, 2), 1, new[] { 1 }, new[] { new Vector3(-4, 1.0f, -3) });
        Wait(lf.Runs + 4);
        Assert.True(lf.TryGet(1, out var open), "no answer in the street");
        Assert.True(open.Ratio < 0.5f * room.Ratio, $"a source in the open field answered {open.Ratio:G3} against the room's {room.Ratio:G3}: a result left over from the room");
        Assert.True(IrSpectrum.Allowed, "the direct read turned itself off");
    }
}
