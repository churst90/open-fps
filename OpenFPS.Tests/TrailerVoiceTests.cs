using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Physics;
using OpenFPS.Common;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The trailer's own voice (docs/TRAILER.md stage 4): eight tyres in four dual positions, its road water,
/// its wheels' spins and its own strikes, with no engine, fan, exhaust, intake or horn.
/// </summary>
public class TrailerVoiceTests
{
    private readonly ITestOutputHelper _o;
    public TrailerVoiceTests(ITestOutputHelper o) => _o = o;

    private const int Rate = 48000;
    private const float Speed = 20f;
    private const string Key = "trailer:dry_van_48";
    private static readonly TrailerProfile Profile = TrailerProfile.ByName("dry_van_48");

    internal static TrailerVoiceState Make(int seed = 11, float speed = Speed, bool body = false)
    {
        var voice = Assert.IsType<TrailerVoiceState>(VoiceBuilds.Make(ModelSynth.Trailer, Key, seed, 0f, Rate, new StopwatchAudioClock()));
        voice.TargetSpeed = speed;
        voice.BodyMix = body ? 1f : 0f;
        return voice;
    }

    private static WheelState Wheel(float load, float spin, float waterMm = 0f)
        => WheelState.Encode(load, spin, 0f, 0f, OpenFPS.Materials.RoadSurfaces.IndexOf("Asphalt"), 0f, waterMm);

    /// <summary>Three seconds after half a second's warm-up, in pascals at a metre; RMS, peak, bands and peaks.</summary>
    internal static (float RmsDb, float PeakDb, float[] BandsDb, (float Hz, float Db)[] Peaks) MeasureVoice(TrailerVoiceState voice, float seconds = 3f)
    {
        var warm = new float[(int)(Rate * 0.5f)];
        voice.Render(warm);
        int n = (int)(Rate * seconds);
        var buf = new float[n];
        voice.Render(buf);
        double sum = 0;
        float peak = 0;
        for (int i = 0; i < n; i++)
        {
            float pa = buf[i] * voice.PascalsAtFullScale;
            buf[i] = pa;
            sum += (double)pa * pa;
            peak = MathF.Max(peak, MathF.Abs(pa));
        }
        float rmsDb = 20f * MathF.Log10(MathF.Max(MathF.Sqrt((float)(sum / n)), 1e-9f) / 20e-6f);
        float peakDb = 20f * MathF.Log10(MathF.Max(peak, 1e-9f) / 20e-6f);
        var (bands, peaks) = Analyse(buf, Rate);
        return (rmsDb, peakDb, bands, peaks);
    }

    internal static (float RmsDb, float PeakDb, float[] BandsDb, (float Hz, float Db)[] Peaks) Measure(float speed, int seed = 11, float seconds = 3f, bool body = false)
        => MeasureVoice(Make(seed, speed, body), seconds);

    /// <summary>Hann-windowed band RMS in dB SPL and the strongest spectral bins, 100 Hz..8 kHz.</summary>
    private static (float[] BandsDb, (float Hz, float Db)[] Peaks) Analyse(float[] pcm, float rate, int fft = 4096)
    {
        int hop = fft / 2;
        var hann = new float[fft];
        double w2 = 0;
        for (int i = 0; i < fft; i++)
        {
            hann[i] = 0.5f - 0.5f * MathF.Cos(2f * MathF.PI * i / (fft - 1));
            w2 += (double)hann[i] * hann[i];
        }
        w2 /= fft;
        var avg = new double[fft / 2];
        var band = new double[Spectrum.BandCount];
        int windows = 0;
        var x = new Complex[fft];
        for (int start = 0; start + fft <= pcm.Length; start += hop)
        {
            for (int i = 0; i < fft; i++) x[i] = new Complex(pcm[start + i] * hann[i], 0);
            Spectrum.Fft(x);
            for (int k = 1; k < fft / 2; k++)
            {
                double p = x[k].Real * x[k].Real + x[k].Imaginary * x[k].Imaginary;
                avg[k] += p;
                for (int b = 0; b < band.Length; b++)
                    if (k * rate / fft >= Spectrum.BandEdges[b] && k * rate / fft < Spectrum.BandEdges[b + 1]) band[b] += p;
            }
            windows++;
        }
        double scale = 2.0 / (fft * (double)fft * w2 * Math.Max(1, windows));
        var bands = new float[Spectrum.BandCount];
        for (int b = 0; b < bands.Length; b++)
            bands[b] = (float)(10.0 * Math.Log10(Math.Max(band[b] * scale, 1e-30) / (20e-6 * 20e-6)));
        var peaks = new List<(int Bin, double Power)>();
        int lo = (int)(100f * fft / rate), hi = (int)(8000f * fft / rate);
        for (int k = lo; k <= hi; k++)
        {
            if (avg[k] < avg[k - 1] || avg[k] < avg[k + 1]) continue;
            peaks.Add((k, avg[k]));
        }
        var top = peaks.OrderByDescending(p => p.Power).Take(5)
            .Select(p => (p.Bin * rate / fft, (float)(10.0 * Math.Log10(Math.Max(p.Power * scale, 1e-30) / (20e-6 * 20e-6)))))
            .OrderByDescending(p => p.Item2).ToArray();
        return (bands, top);
    }

    private static string Say((float RmsDb, float PeakDb, float[] BandsDb, (float Hz, float Db)[] Peaks) m)
    {
        var bands = string.Join(", ", m.BandsDb.Select((db, i) => $"{Spectrum.BandName(i)} {db:F1}"));
        var peaks = string.Join(", ", m.Peaks.Select(p => $"{p.Hz:F1} Hz {p.Db:F1}"));
        return $"RMS {m.RmsDb:F2} dB SPL, peak {m.PeakDb:F2}; bands: {bands}; peaks: {peaks}";
    }

    /// <summary>The trailer builds its own tyre voice, and no engine voice is made for it.</summary>
    [Fact]
    public void TheTrailerBuildsItsTyreVoiceAndNoEngineVoice()
    {
        Assert.True(VoiceBuilds.Makes(ModelSynth.Trailer));
        Assert.False(VoiceBuilds.Makes(ModelSynth.Engine));
        var made = VoiceBuilds.Make(ModelSynth.Trailer, Key, 11, 0f, Rate, new StopwatchAudioClock());
        Assert.IsType<TrailerVoiceState>(made);
        Assert.IsNotType<EngineVoiceState>(made);
        Assert.Equal(8, Profile.TyreCount);
        Assert.Equal(Profile.Tyres.ReferenceDb + 10f * MathF.Log10(8f), Profile.SourceLevelDb, 3);
    }

    /// <summary>The voice is made off the thread that places sounds, and renders the same as one made in place.</summary>
    [Fact]
    public void TheTrailerVoiceIsMadeOffThePlacementThread()
    {
        var builds = new VoiceBuilds(new StopwatchAudioClock());
        var emitter = new SpatialEmitter { EntityId = 42, IsSynth = true, PhysicalKey = Key, Seed = 5, EngineRunning = true };
        var (before, _) = PlacementThread.HeavyOnThisThread;
        PhysicalVoiceState? offThread;
        using (PlacementThread.Enter())
        {
            Assert.Equal(VoiceBuilds.Taken.Making, builds.Take(emitter, ModelSynth.Trailer, Rate, out _, out _));
            builds.WaitAll();
            Assert.Equal(VoiceBuilds.Taken.Made, builds.Take(emitter, ModelSynth.Trailer, Rate, out offThread, out _));
            Assert.IsType<TrailerVoiceState>(offThread);
        }
        Assert.Equal(before, PlacementThread.HeavyOnThisThread.Count);
        var inPlace = VoiceBuilds.Make(ModelSynth.Trailer, Key, 5, 0f, Rate, new StopwatchAudioClock());
        Assert.IsType<TrailerVoiceState>(inPlace);
        ((TrailerVoiceState)offThread!).TargetSpeed = Speed;
        ((TrailerVoiceState)inPlace!).TargetSpeed = Speed;
        var a = new float[Rate / 2];
        var b = new float[Rate / 2];
        offThread!.Render(a);
        inPlace!.Render(b);
        Assert.True(a.AsSpan().SequenceEqual(b), "a trailer voice made off the placement thread renders differently");
        using (PlacementThread.Enter()) _ = new TrailerVoiceState(Profile, Rate, 11);
        Assert.Equal("A trailer's voice", PlacementThread.HeavyOnThisThread.Last);
    }

    /// <summary>
    /// A trailer is admitted by the machine budget as its own physical voice, never by the engine budget and
    /// never as an engine voice: one engine slot on the map is still a car's, and the trailer's key is its own.
    /// </summary>
    [Fact]
    public void ATrailerIsAMachineVoiceAndTakesNoEngineBudget()
    {
        var h = new ClientAudioHarness(options: new AudioWorldOptions { Budgets = new VoiceBudgets { Engines = 1, Machines = 8 } });
        h.StandAt(Vector3.Zero);
        h.AddCar(1, "v6", new Vector3(0f, 0f, 10f));
        h.AddCar(2, "v6", new Vector3(0f, 0f, 12f));
        var trailer = new Vector3(0f, 0f, 8f);
        var velocity = new Vector3(0f, 0f, 15f);
        h.AddTrailer(701, trailer, velocity);
        Assert.True(h.TickUntil(() => h.Mixer.WasStarted(701), 60));
        Assert.True(h.Audio.World.IsLiveMachine(701));
        Assert.False(h.Audio.World.IsLiveEngine(701));
        Assert.True(h.Audio.World.IsLiveEngine(1), "the one engine slot went to a car, not the trailer");
        Assert.False(h.Audio.World.IsLiveEngine(2));
        Assert.True(h.Audio.World.Voices.TryGet(701, out var entry));
        Assert.Equal(VoiceKind.Machine, entry.Kind);
        Assert.Equal(701, entry.VoiceId);
        Assert.Equal(VoiceKind.Machine, h.Mixer.StartedKinds[h.Mixer.Started.FindIndex(e => e.EntityId == 701)]);
        var e = h.Mixer.Latest[701];
        Assert.Equal(Key, e.PhysicalKey);
        Assert.Equal(Key, e.SoundId);
        Assert.Equal("", e.EngineKey);
        Assert.Equal(velocity.Length(), e.EngineSpeed, 3);
        Assert.Equal(Profile.SourceLevelDb, e.EarLevelDb, 3);
        var (_, reference) = h.Facade.Hearing.PlaceWorking(Profile.SourceLevelDb, Profile.ExtentMetres, OpenFPS.Sound.Loudness.RoadVehicleWorkingMetres);
        Assert.Equal(reference, e.MinDistance, 3);
        Assert.False(e.Interior);
    }

    /// <summary>
    /// The trailer alone at its stated cruise: 20 m/s (72 km/h), one metre from the tyres and 7.5 m away,
    /// bands and peaks as the tyre and tread laws make them, with the 1.5-power speed law between 20 and 30 m/s.
    /// </summary>
    [Fact]
    public void TheTrailerAloneFingerprint()
    {
        var m = Measure(Speed);
        float at75 = m.RmsDb - 20f * MathF.Log10(7.5f);
        _o.WriteLine($"at {Speed} m/s, 1 m: {Say(m)}");
        _o.WriteLine($"at {Speed} m/s, 7.5 m: RMS {at75:F2} dB SPL, peak {m.PeakDb - 20f * MathF.Log10(7.5f):F2}");
        Assert.InRange(m.RmsDb, 93.0f, 94.2f);
        Assert.InRange(m.PeakDb, 105.4f, 107.0f);
        Assert.InRange(at75, 75.4f, 76.7f);
        float[] expectedBands = { 57.2f, 66.4f, 76.3f, 83.2f, 90.5f, 87.9f, 83.9f, 77.1f, 69.9f };
        for (int b = 0; b < expectedBands.Length; b++)
            Assert.True(MathF.Abs(m.BandsDb[b] - expectedBands[b]) < 0.8f,
                $"{Spectrum.BandName(b)} measured {m.BandsDb[b]:F1} dB, fingerprint {expectedBands[b]:F1}");
        Assert.InRange(m.Peaks[0].Hz, 597f, 622f);
        Assert.InRange(m.Peaks[0].Db, 83.9f, 85.4f);

        var fast = Measure(30f);
        _o.WriteLine($"at 30 m/s, 1 m: {Say(fast)}");
        Assert.InRange(fast.RmsDb - m.RmsDb, 5.0f, 5.6f);
    }

    /// <summary>
    /// The trailer with its empty box body at the stage 4 cruise and distances: the tyres plus the box's
    /// low panel and cavity modes and its ring, driven by the road and the wheel strikes.
    /// </summary>
    [Fact]
    public void TheTrailerWithItsBodyFingerprint()
    {
        var m = Measure(Speed, body: true);
        float at75 = m.RmsDb - 20f * MathF.Log10(7.5f);
        _o.WriteLine($"with body at {Speed} m/s, 1 m: {Say(m)}");
        _o.WriteLine($"with body at {Speed} m/s, 7.5 m: RMS {at75:F2} dB SPL, peak {m.PeakDb - 20f * MathF.Log10(7.5f):F2}");
        var tyres = Measure(Speed);
        _o.WriteLine($"tyres alone at {Speed} m/s, 1 m: {Say(tyres)}");
        Assert.InRange(m.RmsDb, 93.3f, 94.0f);
        Assert.InRange(m.PeakDb, 105.3f, 106.9f);
        Assert.InRange(at75, 75.4f, 76.7f);
        float[] expectedBands = { 58.6f, 66.7f, 76.4f, 83.2f, 90.5f, 88.1f, 83.9f, 77.1f, 69.9f };
        for (int b = 0; b < expectedBands.Length; b++)
            Assert.True(MathF.Abs(m.BandsDb[b] - expectedBands[b]) < 0.8f,
                $"{Spectrum.BandName(b)} measured {m.BandsDb[b]:F1} dB, fingerprint {expectedBands[b]:F1}");
        Assert.InRange(m.Peaks[0].Hz, 597f, 622f);
        Assert.InRange(m.Peaks[0].Db, 83.9f, 85.4f);
        Assert.True(m.BandsDb[0] > tyres.BandsDb[0] + 0.8f,
            $"the box lifted the 30-60 Hz band only from {tyres.BandsDb[0]:F1} to {m.BandsDb[0]:F1} dB");
    }

    /// <summary>A wheel strike drives the box: with the tyres silent and the body on, the box rings on after
    /// the 0.25 s strike has ended; with BodyMix off it is silent then.</summary>
    [Fact]
    public void TheTrailerBodyRingsAfterAWheelStrike()
    {
        static float[] AfterStrike(float bodyMix)
        {
            var clock = new SteppedAudioClock();
            var voice = new TrailerVoiceState(Profile, Rate, 11) { TargetSpeed = 0f, BodyMix = bodyMix, Clock = clock };
            var warm = new float[Rate / 2];
            voice.Render(warm);
            voice.QueueStrikes(new[] { new WheelStrike(0, clock.Now, 20f, 0.01f) });
            var buf = new float[Rate];
            voice.Render(buf);
            return buf;
        }
        float Energy(float[] pcm, int from, int to)
        {
            double sum = 0;
            for (int i = from; i < to; i++) { float pa = pcm[i] * 0.02f; sum += pa * pa; }
            return (float)sum;
        }
        var withBody = AfterStrike(1f);
        var tyresOnly = AfterStrike(0f);
        // 0.3 s to 0.9 s after the strike: the strike itself has ended at 0.25 s, the box is still ringing.
        float ring = Energy(withBody, (int)(0.3f * Rate), (int)(0.9f * Rate));
        float none = Energy(tyresOnly, (int)(0.3f * Rate), (int)(0.9f * Rate));
        _o.WriteLine($"box energy after the strike {ring:E3} against {none:E3} without the body");
        Assert.True(ring > none * 10f, $"the box did not ring on after a strike: {ring:E3} against {none:E3}");
    }

    /// <summary>
    /// The wire's wheels drive the trailer's road speed, water and tread phase, not the emitter's fallback:
    /// a wheel spinning at 20 rad/s on a 40 m/s emitter sounds at 20 rad/s, and water on the wire wheels sprays.
    /// </summary>
    [Fact]
    public void TheTrailerTakesItsSpeedWaterAndTreadFromItsWireWheels()
    {
        float load = Profile.EmptyMassKg * OpenFPS.Physics.Earth.StandardGravity / 4f;
        const float Spin = 20f;
        var voice = new TrailerVoiceState(Profile, Rate, 11) { TargetSpeed = 40f, BodyMix = 0f };
        voice.Wheels = new[] { Wheel(load, Spin), Wheel(load, Spin), Wheel(load, Spin), Wheel(load, Spin) };
        var dry = MeasureVoice(voice);
        _o.WriteLine($"wire spin {Spin} rad/s with TargetSpeed 40: {Say(dry)}");
        float blockHz = Spin / (2f * MathF.PI) * Profile.Tyres.TreadBlocks;
        float expectedSpeed = Spin * TrailerGeometry.TyreUnloadedRadiusMetres;
        float expectedLevel = Profile.SourceLevelDb + 30f * MathF.Log10(expectedSpeed / 20f);
        Assert.InRange(dry.RmsDb, expectedLevel - 1.2f, expectedLevel + 0.8f);
        Assert.InRange(dry.Peaks[0].Hz, blockHz - 12f, blockHz + 12f);

        var wetVoice = new TrailerVoiceState(Profile, Rate, 11) { TargetSpeed = 40f, BodyMix = 0f };
        wetVoice.Wheels = new[] { Wheel(load, Spin, 2f), Wheel(load, Spin, 2f), Wheel(load, Spin, 2f), Wheel(load, Spin, 2f) };
        var wet = MeasureVoice(wetVoice);
        _o.WriteLine($"wire water 2 mm, spin {Spin}: RMS {wet.RmsDb:F2} dB SPL");
        Assert.True(wet.RmsDb > dry.RmsDb + 3f, $"water on the trailer's wire wheels added only {wet.RmsDb - dry.RmsDb:F2} dB");
    }

    /// <summary>Each of the four trailer wheels strikes each rail once, front tandem axle before rear, independently of a tractor's.</summary>
    [Fact]
    public void EveryTrailerWheelStrikesEachRailInItsOwnOrder()
    {
        var h = new ClientAudioHarness();
        h.Audio.SetCrossings(new[] { new CrossingRails { Name = "test", Centre = Vector3.Zero, Along = Vector3.UnitX, HalfLengthMetres = 7f } });
        float v = 10f;
        var trailerStrikes = new List<WheelStrike>();
        var tractorStrikes = new List<WheelStrike>();
        double t0 = 100.0;
        for (int f = 0; f <= 240; f++)
        {
            double now = t0 + f / 60.0;
            var pos = new Vector3(1.5f, 0f, -12f + v * (float)(f / 60.0));
            var state = new SourceState { Position = pos, Rotation = Quaternion.Identity, Velocity = new Vector3(0f, 0f, v) };
            var trailer = new AudioSource(77); trailer.Set(default, state);
            var tractor = new AudioSource(78); tractor.Set(default, state);
            if (h.Audio.World.RoadStrikes(trailer, Key, now) is { } tb) trailerStrikes.AddRange(tb);
            if (h.Audio.World.RoadStrikes(tractor, "diesel_truck", now) is { } rb) tractorStrikes.AddRange(rb);
        }
        foreach (var s in trailerStrikes.OrderBy(s => s.At))
            _o.WriteLine($"trailer wheel {s.Wheel} at {s.At - t0:F3} s, {20 * Math.Log10(s.Pascals / 20e-6):F1} dB peak, contact {s.ContactSeconds * 1000:F1} ms");
        Assert.Equal(TrailerGeometry.WheelPositions * 2, trailerStrikes.Count);
        Assert.Equal(trailerStrikes.Count, trailerStrikes.Select(s => (s.Wheel, Math.Round(s.At, 3))).Distinct().Count());
        foreach (var g in trailerStrikes.GroupBy(s => s.Wheel))
        {
            var two = g.OrderBy(s => s.At).ToArray();
            Assert.Equal(CrossingRails.StandardRailCentres / v, two[1].At - two[0].At, 2);
        }
        double front = trailerStrikes.Where(s => s.Wheel < 2).Min(s => s.At);
        double rear = trailerStrikes.Where(s => s.Wheel >= 2).Min(s => s.At);
        Assert.Equal((TrailerGeometry.TandemAxleForwardZ - TrailerGeometry.TandemAxleRearZ) / v, rear - front, 2);
        Assert.Equal(new WheelDynamics(OpenFPS.Models.MachineRegistry.VehicleFor("diesel_truck").Mechanics).Wheels.Length * 2, tractorStrikes.Count);
    }
}
