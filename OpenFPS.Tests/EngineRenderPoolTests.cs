using OpenFPS.Sound;
using System.Diagnostics;
using OpenFPS.Audio.Fmod;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The render pool's workers share one sweep down the voices (EngineRenderPool.Work). With a fixed share
/// each, a worker held by one slow voice (a train's tap waiting on its train's lock, 2026-10-07) starved
/// every voice in its share while the other workers had time.
/// </summary>
public class EngineRenderPoolTests
{
    private readonly ITestOutputHelper _o;
    public EngineRenderPoolTests(ITestOutputHelper o) => _o = o;

    private sealed class Fake : IRenderedVoice
    {
        private readonly int _sleepMs;
        private readonly Stopwatch _clock;
        private int _busy;
        public long LastAt = -1, WorstGap;
        public Fake(int sleepMs, Stopwatch clock) { _sleepMs = sleepMs; _clock = clock; }
        public void Produce()
        {
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return;
            long now = _clock.ElapsedMilliseconds;
            if (LastAt >= 0 && now > 300) WorstGap = Math.Max(WorstGap, now - LastAt);
            LastAt = now;
            if (_sleepMs > 0) Thread.Sleep(_sleepMs);
            Volatile.Write(ref _busy, 0);
        }
    }

    [Fact]
    public void A_slow_voice_holds_up_only_itself()
    {
        var clock = Stopwatch.StartNew();
        var slow = new Fake(1000, clock);
        var fast = Enumerable.Range(0, 24).Select(_ => new Fake(0, clock)).ToArray();
        var list = new List<IRenderedVoice> { slow };
        list.AddRange(fast);
        using (var pool = new EngineRenderPool(() => new List<IRenderedVoice>(list)))
            Thread.Sleep(2500);
        long worst = fast.Max(f => f.WorstGap);
        _o.WriteLine($"the longest any quick voice waited for a worker: {worst} ms, with one voice taking 1000 ms a pass");
        Assert.True(worst < 400, $"a quick voice waited {worst} ms behind the slow one");
    }

    /// <summary>
    /// The pool's visit builds at most a slice of lead beyond what the mixer played. A new engine's whole first
    /// fill in one visit held a worker 80-290 ms at a city login, 2026-12-10, and with 37 arriving every worker was
    /// in one while the voices already playing starved. The voice must still be heard only with its whole lead,
    /// and a voice that is keeping up must stay up when the visits come further apart than a slice.
    /// </summary>
    [Fact]
    public void A_new_voice_fills_in_slices_and_one_that_keeps_up_stays_up()
    {
        const int Rate = 48000, Block = 1024;
        var voice = new EngineVoiceState(VehicleProfile.ByName("i4_midsize"), Rate, 7) { TargetSpeed = 10f };
        voice.PlaceAtSpeed(10f);
        long slice = (long)(EngineRenderPool.SliceSeconds * Rate);

        int visits = 0;
        long before = 0;
        while (!voice.Primed && visits < 100)
        {
            voice.Produce(EngineRenderPool.SliceSeconds);
            visits++;
            if (voice.Primed) break;
            Assert.True(voice.Lead - before <= slice + 512, $"visit {visits} built {voice.Lead - before} samples, over a slice");
            before = voice.Lead;
        }
        int lead = (int)(EngineVoiceState.MinLeadSeconds * Rate);
        _o.WriteLine($"primed after {visits} visits with {voice.Lead} samples ahead (a lead is {lead})");
        Assert.True(voice.Primed, "the voice never primed");
        Assert.True(visits > 3, $"primed after {visits} visits: the fill was not sliced");
        Assert.True(voice.Lead >= lead, $"heard with {voice.Lead} samples ahead, less than a lead of {lead}");

        // Four blocks (85 ms) between visits, longer than a slice: each visit replaces what was played.
        var block = new float[Block];
        for (int b = 0; b < 3 * Rate / Block; b++)
        {
            voice.Consume(block);
            if (b % 4 == 3) voice.Produce(EngineRenderPool.SliceSeconds);
        }
        Assert.Equal(0, voice.Starves);
    }
}
