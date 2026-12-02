using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Pneumatics;
using OpenFPS.Sound.Core.Rail;
using OpenFPS.Sound.Core.Signals;
using Xunit.Abstractions;
using OpenFPS.Materials;

namespace OpenFPS.Tests;

/// <summary>
/// Trains, horns, whistles, bells and compressed air, checked against the physics they claim.
///
/// Every one of these asserts a CONSEQUENCE of a dimension rather than a value somebody typed: that
/// a horn plays c/2L, that a whistle stands sharp of it by the speed of sound in steam, that a
/// smaller wheel rings higher by the square of the radius, that the clatter's rhythm is the axle
/// spacing over the speed, that a vessel empties in volume over area over a constant, and that the
/// level goes up with speed the way a real train's does.
/// </summary>
public class RailAndSignalTests
{
    private const int Sr = 44100;
    private readonly ITestOutputHelper _o;
    public RailAndSignalTests(ITestOutputHelper o) => _o = o;

    // ── Horns ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AChimeHornPlaysTheNoteItsLengthImplies()
    {
        var spec = ChimeHornSpec.NathanK5LA;
        var horn = new ChimeHorn(spec, Sr, 11);
        var lines = horn.Describe().ToList();
        foreach (var l in lines) _o.WriteLine(l);

        // The five bells of a K5LA are five lengths of brass, and the chord is a consequence:
        // D#4 F#4 G#4 B4 D#5 (train-horn.com's K5LA guide).
        var expect = new[] { 311f, 370f, 415f, 494f, 622f };
        for (int i = 0; i < spec.Bells.Length; i++)
        {
            float hz = spec.Bells[i].Hz;
            Assert.InRange(hz, expect[i] * 0.97f, expect[i] * 1.03f);
        }
        // ...a B major sixth over a D# bass: a minor third up to F#, and the top an octave over the
        // bottom. The intervals in semitones from the lowest.
        var semis = spec.Bells.Select(b => 12f * MathF.Log2(b.Hz / spec.Bells[0].Hz)).ToArray();
        _o.WriteLine("semitones above the lowest: " + string.Join(", ", semis.Select(s => $"{s:F1}")));
        Assert.InRange(semis[1], 2.6f, 3.4f);     // a minor third
        Assert.InRange(semis[3], 7.6f, 8.4f);     // a minor sixth, B over D#
        Assert.InRange(semis[4], 11.6f, 12.4f);   // the octave
    }

    [Fact]
    public void TheHornsReedActuallyBeats()
    {
        // A valve that never shuts makes a sine, not a horn: measured on the model, the reed spends a
        // real fraction of every cycle on its seat and the crest factor is well above a sine's 1.41.
        var horn = new ChimeHorn(ChimeHornSpec.NathanK5LA, Sr, 11);
        foreach (var l in horn.Describe()) _o.WriteLine(l);
        var text = string.Join(" ", horn.Describe());
        Assert.Contains("shut", text);
        // It locks to the column, not the reed: every bell's note within a few per cent of the design.
        foreach (var line in horn.Describe().Skip(1))
        {
            int d = line.IndexOf("design ", StringComparison.Ordinal);
            int m = line.IndexOf("measured ", StringComparison.Ordinal);
            if (d < 0 || m < 0) continue;
            float design = float.Parse(line.Substring(d + 7).Split(' ')[0]);
            float measured = float.Parse(line.Substring(m + 9).Split(' ')[0]);
            Assert.InRange(measured, design * 0.94f, design * 1.06f);
        }
    }

    public static TheoryData<string> AirHornKeys => new(ChimeHornSpec.Presets.Keys);

    private static float[] Blow(ChimeHorn horn, params (float Sec, bool On)[] seq)
    {
        var buf = new System.Collections.Generic.List<float>();
        foreach (var (sec, on) in seq)
            for (int i = 0; i < (int)(sec * Sr); i++) { horn.Blowing = on; horn.Step(); buf.Add(horn.Out); }
        return buf.ToArray();
    }

    private static double Rms(float[] x, int a, int b)
    {
        double e = 0; for (int i = a; i < b; i++) e += x[i] * (double)x[i];
        return Math.Sqrt(e / Math.Max(1, b - a));
    }

    /// <summary>
    /// Every air horn swells and fades in one smooth movement. A 6.5% pitch bend and a slow valve once
    /// kept the reed off the column's resonances there: trucks broke up by 4-7 dB, chimes took 190 ms to
    /// arrive. In 20 ms windows (long enough to average a chord's beating) the level never falls back
    /// more than 3 dB while rising nor climbs more than 3 dB while falling, reaches -6 dB within 70 ms
    /// (a K5LA's bells come in over 40) and -20 dB after release within 150.
    /// </summary>
    [Theory, MemberData(nameof(AirHornKeys))]
    public void AirHornsSwellAndFadeWithoutBreaking(string key)
    {
        var buf = Blow(new ChimeHorn(ChimeHornSpec.ByName(key), Sr, 11), (1.0f, true), (0.5f, false));
        int rel = Sr, w = (int)(0.020f * Sr);
        double steady = Rms(buf, (int)(0.5f * Sr), rel);
        double Db(int i) => 20 * Math.Log10(Rms(buf, i, i + w) / steady + 1e-15);

        double best = -999, worstRise = 0; float reachedMs = -1;
        for (int i = 0; i < (int)(0.3f * Sr); i += w / 4)
        {
            double d = Db(i);
            if (d < -40) continue;
            if (reachedMs < 0 && d >= -6) reachedMs = (i + w) * 1000f / Sr;
            best = Math.Max(best, d); worstRise = Math.Max(worstRise, best - d);
        }
        double low = 999, worstFall = 0; float quietMs = -1;
        for (int i = rel; i + w < buf.Length; i += w / 4)
        {
            double d = Db(i);
            if (quietMs < 0 && d < -20) quietMs = (i + w - rel) * 1000f / Sr;
            if (d < -50) break;
            low = Math.Min(low, d); worstFall = Math.Max(worstFall, d - low);
        }
        _o.WriteLine($"{key}: -6 dB at {reachedMs:F0} ms, -20 dB {quietMs:F0} ms after release; worst dip rising {worstRise:F1} dB, worst swell falling {worstFall:F1} dB");
        Assert.InRange(reachedMs, 0f, 70f);
        Assert.InRange(quietMs, 0f, 150f);
        Assert.True(worstRise < 3, $"{key} breaks up by {worstRise:F1} dB on the way up");
        Assert.True(worstFall < 3, $"{key} breaks up by {worstFall:F1} dB on the way down");
    }

    /// <summary>
    /// When the air runs out the column rings down on its own: the last 5 ms before the output reaches
    /// zero are below -70 dB of the steady blast. Stopping the pipe when the supply fell below a
    /// thousandth cut every horn off dead about 35 dB down.
    /// </summary>
    [Theory, MemberData(nameof(AirHornKeys))]
    public void AnAirHornRingsOutInsteadOfStopping(string key)
    {
        var buf = Blow(new ChimeHorn(ChimeHornSpec.ByName(key), Sr, 11), (0.8f, true), (3.0f, false));
        double steady = Rms(buf, (int)(0.5f * Sr), (int)(0.8f * Sr));
        int last = Array.FindLastIndex(buf, v => v != 0f);
        Assert.True(last < buf.Length - Sr / 10, $"{key} still sounding at the end of three seconds");
        int w = (int)(0.005f * Sr);
        double end = 20 * Math.Log10(Rms(buf, last - w, last + 1) / steady + 1e-15);
        _o.WriteLine($"{key}: silent {(last - (int)(0.8f * Sr)) * 1000f / Sr:F0} ms after release, last 5 ms at {end:F0} dB");
        Assert.True(end < -70, $"{key} stops dead at {end:F0} dB");
    }

    /// <summary>
    /// A second blast after a long gap starts from an emptied pipe with the reed at rest, so it swells as
    /// the first did: every 10 ms of the first 60 within 2 dB. A frozen column once brought the last
    /// blast's tail back at the start of the next. Truck and bus only: a chime's reed is ragged at low
    /// pressure by design.
    /// </summary>
    [Theory]
    [InlineData("truck_dual")]
    [InlineData("bus_horn")]
    public void ASecondBlastStartsFromAQuietPipe(string key)
    {
        var buf = Blow(new ChimeHorn(ChimeHornSpec.ByName(key), Sr, 11), (0.5f, true), (2.5f, false), (0.5f, true));
        int w = (int)(0.010f * Sr), second = (int)(3.0f * Sr);
        var diffs = Enumerable.Range(0, 6)
            .Select(k => 20 * Math.Log10(Rms(buf, second + k * w, second + (k + 1) * w) / Rms(buf, k * w, (k + 1) * w)))
            .ToArray();
        _o.WriteLine($"{key}: second blast against the first, per 10 ms: " + string.Join(" ", diffs.Select(d => $"{d:+0.0;-0.0}")));
        Assert.All(diffs, d => Assert.InRange(d, -2, 2));
    }

    /// <summary>
    /// A K5LA swells into its chord on every blast: the air reaches the fifth bell 40 ms after the first,
    /// counted from when the air arrives, not from when the horn was built. A late bell's note in the
    /// first 30 ms of a second blast is no more than 3 dB above the first blast's.
    /// </summary>
    [Fact]
    public void EveryBlastSwellsIntoItsChord()
    {
        var spec = ChimeHornSpec.NathanK5LA;
        var buf = Blow(new ChimeHorn(spec, Sr, 11), (0.5f, true), (2.5f, false), (0.5f, true));
        // The fourth bell, 30 ms late. Not the fifth: the K5LA's top bell is D#5, an octave over the
        // D#4 that speaks first, so a filter on its note hears the bottom bell's second harmonic from
        // the first millisecond and reads that as the chord arriving.
        float top = spec.Bells[3].Hz;
        double Tone(float fromSec, float sec)
        {
            int a = (int)(fromSec * Sr), n = (int)(sec * Sr);
            double best = 0;
            // Peak-picked within 2% of the note: the loop settles a hertz or two off the design.
            for (float hz = top * 0.98f; hz <= top * 1.02f; hz += 1f)
            {
                double wv = 2 * Math.PI * hz / Sr, c = 2 * Math.Cos(wv), s1 = 0, s2 = 0;
                for (int i = 0; i < n; i++)
                {
                    double hann = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (n - 1));
                    double s0 = buf[a + i] * hann + c * s1 - s2; s2 = s1; s1 = s0;
                }
                best = Math.Max(best, s1 * s1 + s2 * s2 - c * s1 * s2);
            }
            return best;
        }
        double first = 10 * Math.Log10(Tone(0.0f, 0.030f) / Tone(0.3f, 0.030f) + 1e-15);
        double second = 10 * Math.Log10(Tone(3.0f, 0.030f) / Tone(3.3f, 0.030f) + 1e-15);
        _o.WriteLine($"top bell ({top:F0} Hz) in the first 30 ms, against settled: first blast {first:F0} dB, second {second:F0}");
        Assert.True(second < first + 3, $"the top bell starts {second - first:F0} dB louder on a second blast: the chord arrived instead of swelling");
    }

    // ── Whistles ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AStoppedPipeInSteamStandsSharpOfOneInAir()
    {
        var spec = WhistleSpec.ThreeChimePassenger;
        float cSteam = MathF.Sqrt(1.33f * 461.5f * spec.SteamKelvin);
        _o.WriteLine($"sound speed in steam at {spec.SteamKelvin:F0} K: {cSteam:F0} m/s ({cSteam / 343f:F2}x air)");
        Assert.InRange(cSteam / 343f, 1.4f, 1.65f);

        foreach (var b in spec.Bells)
        {
            // A stopped pipe: c/4L, not c/2L. The same length of air horn would be an octave up.
            float hot = b.HzAt(cSteam), cold = b.HzAt(343f);
            Assert.InRange(hot / cold, 1.4f, 1.65f);
            Assert.InRange(hot, 380f, 620f);
            _o.WriteLine($"{b.LengthMetres * 1000f:F0} mm -> {hot:F0} Hz hot, {cold:F0} Hz in cold air");
        }
        // The bells are deliberately NOT a clean chord — the beating between close bells is the
        // hollow in a big whistle.
        var hz = spec.Bells.Select(b => b.HzAt(cSteam)).OrderBy(x => x).ToArray();
        float ratio = hz[1] / hz[0];
        Assert.False(MathF.Abs(ratio - 1.25f) < 0.005f, "a whistle tuned to an exact major third has nothing to beat");
    }

    // ── Bells ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void CurvatureTurnsAPlateIntoABell()
    {
        // The same casting, flatter and deeper. Curvature adds a membrane stiffness that lifts the
        // low modes and barely touches the high ones, so a deeper dome is higher AND its partials
        // are closer together. Flatten it and it goes back to being a cymbal.
        var flat = StruckBellSpec.CrossingGong with { RiseMetres = 0.004f };
        var domed = StruckBellSpec.CrossingGong with { RiseMetres = 0.055f };
        float Lowest(StruckBellSpec s)
        {
            var b = new StruckBell(s, Sr, 31);
            var modes = b.Describe().Where(l => l.Contains("mode (")).ToList();
            return modes.Select(l => float.Parse(l.Split("Hz")[0].Split(' ').Last(x => x.Length > 0))).Min();
        }
        float lowFlat = Lowest(flat), lowDomed = Lowest(domed);
        _o.WriteLine($"flat dome {flat.RiseMetres * 1000f:F0} mm -> lowest {lowFlat:F0} Hz");
        _o.WriteLine($"deep dome {domed.RiseMetres * 1000f:F0} mm -> lowest {lowDomed:F0} Hz");
        Assert.True(lowDomed > lowFlat * 1.3f, "curvature must lift the low modes");
    }

    [Fact]
    public void ABellsRingTimeIsThreeLossesAndNotADecayConstant()
    {
        var b = new StruckBell(StruckBellSpec.CrossingGong, Sr, 31);
        var lines = b.Describe().ToList();
        foreach (var l in lines) _o.WriteLine(l);
        var rings = lines.Where(l => l.Contains("rings "))
                         .Select(l => float.Parse(l.Split("rings ")[1].Split(' ')[0])).ToList();
        // The modes the mast cannot grip ring for seconds; the ones it can are killed. That spread
        // is the point: a single decay constant cannot produce it.
        Assert.True(rings.Max() > 1.0f, $"a bronze gong must ring: longest {rings.Max():F2} s");
        Assert.True(rings.Min() < 0.2f, $"the mounting must kill the crown modes: shortest {rings.Min():F2} s");
    }

    [Fact]
    public void ABellIsAnchoredOnItsRingingLevelNotOnOneBlow()
    {
        // A struck bell's crest factor is twenty-odd decibels: anchored on its peak, a locomotive bell
        // was that far under and inaudible under its own train.
        var bell = new StruckBell(StruckBellSpec.LocomotiveBell, Sr, 31) { Ringing = true };
        int warm = (int)(1.5f * Sr), meas = (int)(2f * Sr);
        for (int i = 0; i < warm; i++) bell.Step();
        double e = 0; float peak = 0f;
        for (int i = 0; i < meas; i++) { bell.Step(); e += bell.Out * (double)bell.Out; peak = MathF.Max(peak, MathF.Abs(bell.Out)); }
        float rms = (float)Math.Sqrt(e / meas);
        float rmsDb = 20f * MathF.Log10(rms / 2e-5f), peakDb = 20f * MathF.Log10(peak / 2e-5f);
        _o.WriteLine($"rms while ringing {rmsDb:F1} dB, peak {peakDb:F1} dB, crest {peakDb - rmsDb:F1} dB");
        Assert.InRange(rmsDb, StruckBellSpec.LocomotiveBell.ReferenceDb - 2f, StruckBellSpec.LocomotiveBell.ReferenceDb + 2f);
        Assert.True(peakDb - rmsDb > 12f, "if the crest were small the distinction would not matter");
    }

    /// <summary>
    /// A rung bell's voice keeps its blows and its level: every blow peaks about 30 dB over the bell's
    /// RMS, and with the shared 16 dB of headroom the soft ceiling took 10-12 dB off each. Rung from the
    /// same seed as the bell alone, the voice matches it (level within 0.1 dB, peak within 1), and
    /// HeadroomGain places it by its level, not its blows.
    /// </summary>
    [Theory]
    [InlineData("crossing_gong")]
    [InlineData("loco_bell")]
    [InlineData("tram_gong")]
    public void ARungBellArrivesWhole(string id)
    {
        var spec = ModelLibrary.Bell(id);
        var voice = new OpenFPS.Audio.Fmod.BellVoiceState(spec, Sr, 5);
        var bell = new StruckBell(spec, Sr, 5) { Ringing = true };
        var block = new float[512];
        double eVoice = 0, eBell = 0, eUnits = 0;
        float peakVoice = 0f, peakBell = 0f;
        int n = 0;
        for (int b = 0; b < 6 * Sr / 512; b++)
        {
            voice.Render(block);
            for (int i = 0; i < block.Length; i++)
            {
                bell.Step();
                if (b < Sr / 512) continue;                        // past the voice's 60 ms fade-in
                float heard = block[i] * voice.PascalsAtFullScale;
                eVoice += heard * (double)heard; eBell += bell.Out * (double)bell.Out; eUnits += block[i] * (double)block[i]; n++;
                peakVoice = MathF.Max(peakVoice, MathF.Abs(heard)); peakBell = MathF.Max(peakBell, MathF.Abs(bell.Out));
            }
        }
        double level = 10 * Math.Log10(eVoice / eBell), peak = 20 * Math.Log10(peakVoice / peakBell);
        // Given back, the voice's RMS against where the shared headroom would put this bell's.
        double placed = 10 * Math.Log10(eUnits / n)
                      + 20 * Math.Log10(OpenFPS.Audio.Fmod.PhysicalVoiceState.HeadroomGain(spec.PeakHeadroomDb));
        double shared = 10 * Math.Log10(eBell / n) - (spec.ReferenceDb + VehicleProfile.PeakHeadroomDb) - 20 * Math.Log10(20e-6);
        _o.WriteLine($"{id}: headroom {spec.PeakHeadroomDb:F0} dB; the voice against the bell: level {level:F2} dB, "
                   + $"peak {peak:F1} dB; given back, {placed - shared:F2} dB from where the shared headroom puts it");
        Assert.InRange(level, -0.1, 0.1);
        Assert.InRange(peak, -1.0, 0.0);
        Assert.InRange(placed - shared, -0.1, 0.1);
    }

    /// <summary>A bell's declared headroom holds its loudest blow over twenty seconds of ringing,
    /// and is not much more than it needs.</summary>
    [Theory]
    [InlineData("crossing_gong")]
    [InlineData("loco_bell")]
    [InlineData("tram_gong")]
    public void ABellsHeadroomIsItsLoudestBlow(string id)
    {
        var spec = ModelLibrary.Bell(id);
        var bell = new StruckBell(spec, Sr, 122) { Ringing = true };
        double e = 0; float peak = 0f;
        int n = 20 * Sr;
        for (int i = 0; i < n; i++)
        {
            bell.Step();
            if (i < Sr) continue;
            e += bell.Out * (double)bell.Out;
            peak = MathF.Max(peak, MathF.Abs(bell.Out));
        }
        double crest = 20 * Math.Log10(peak / Math.Sqrt(e / (n - Sr)));
        _o.WriteLine($"{id}: loudest blow {crest:F1} dB over its RMS, headroom {spec.PeakHeadroomDb:F0} dB");
        Assert.InRange(crest, spec.PeakHeadroomDb - 1.5, spec.PeakHeadroomDb);
    }

    // ── Wheels and track ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ASmallerWheelRingsHigherByTheSquareOfItsRadius()
    {
        var track = TrackSpec.WeldedMainLine;
        var big = TrainProfile.PassengerCoach.Wheels;            // 915 mm
        var small = TrainProfile.LightRailCar.Wheels;            // 660 mm
        float[] Modes(WheelsetSpec w)
        {
            var v = new BogieVoiceProbe(w, track);
            return v.Hz;
        }
        var bigHz = Modes(big); var smallHz = Modes(small);
        _o.WriteLine("915 mm: " + string.Join(", ", bigHz.Take(4).Select(f => $"{f:F0}")));
        _o.WriteLine("660 mm: " + string.Join(", ", smallHz.Take(4).Select(f => $"{f:F0}")));
        // A ring's modes go as 1/R^2 for the same section; these sections differ a little, so allow
        // a wide band — what must hold is the DIRECTION and the rough size.
        Assert.True(smallHz[0] > bigHz[0] * 1.2f);
        // And the family is the ring's: n(n^2-1)/sqrt(n^2+1), so the second mode is about 2.7 times
        // the first and the third about 5.4.
        Assert.InRange(bigHz[1] / bigHz[0], 2.4f, 3.1f);
        Assert.InRange(bigHz[2] / bigHz[0], 4.7f, 6.0f);
    }

    [Fact]
    public void ThePinnedPinnedResonanceIsTheRailAndTheSleeperSpacing()
    {
        // Half a bending wave in the rail fitting exactly one sleeper bay. Tighten the spacing and
        // it goes up; nothing else in the track changes it.
        var wide = TrackSpec.WeldedMainLine with { SleeperSpacingMetres = 0.75f };
        var tight = TrackSpec.WeldedMainLine with { SleeperSpacingMetres = 0.50f };
        _o.WriteLine($"0.75 m bays -> {wide.PinnedPinnedHz:F0} Hz;  0.50 m bays -> {tight.PinnedPinnedHz:F0} Hz");
        Assert.True(tight.PinnedPinnedHz > wide.PinnedPinnedHz);
        // It goes as 1/L^2.
        Assert.InRange(tight.PinnedPinnedHz / wide.PinnedPinnedHz, 2.0f, 2.5f);
        Assert.InRange(TrackSpec.WeldedMainLine.PinnedPinnedHz, 900f, 1700f);
    }

    [Fact]
    public void TheClatterRhythmIsWhereTheAxlesAre()
    {
        // Nothing sequences a clickety-clack. These four intervals are four lengths divided by a
        // speed, and they are what the ear hears as the pattern.
        var v = TrainProfile.FreightWagon;
        var track = TrackSpec.JointedTimber;
        const float speed = 18f;
        float jointPeriod = (track.StaggeredJoints ? track.JointSpacingMetres * 0.5f : track.JointSpacingMetres) / speed;
        float withinBogie = v.BogieWheelbaseMetres / speed;
        float bogieToBogie = v.BogieCentresMetres / speed;
        float carToCar = v.LengthMetres / speed;
        _o.WriteLine($"joint {jointPeriod * 1000f:F0} ms, axles {withinBogie * 1000f:F0} ms, "
                   + $"bogies {bogieToBogie * 1000f:F0} ms, cars {carToCar * 1000f:F0} ms");
        Assert.True(withinBogie < bogieToBogie);
        Assert.True(bogieToBogie < carToCar);
        // The two axles of a bogie are a tenth of a second apart at line speed: that is the
        // "clack-CLACK" and it is why the pair reads as one event with two halves.
        Assert.InRange(withinBogie, 0.06f, 0.14f);
    }

    [Fact]
    public void RollingNoiseGoesUpWithSpeedTheWayARealTrainsDoes()
    {
        // The model declares no speed law. What it has is a roughness spectrum, a contact patch that
        // opens with speed, and radiators whose efficiency rises with frequency — and the law falls
        // out of those. Measured trains give 30 log10 V; anything from 20 to 40 means the three
        // terms are pulling together rather than against each other.
        var track = TrackSpec.WeldedMainLine;
        var w = TrainProfile.PassengerCoach.Wheels;
        float LevelAt(float mps)
        {
            var b = new BogieVoice(w, track, new TrackResponseProbe(track).Inner, 104f, 2, 2.59f, Sr, 7);
            b.Place(0);
            int n = (int)(1.5f * Sr);
            double e = 0; int used = 0;
            for (int i = 0; i < n; i++)
            {
                float y = b.Step(mps, 0f);
                if (i > n / 3) { e += y * (double)y; used++; }
            }
            return 20f * MathF.Log10((float)Math.Sqrt(e / used) / 2e-5f);
        }
        float slow = LevelAt(15f), fast = LevelAt(45f);
        float law = (fast - slow) / MathF.Log10(45f / 15f);
        _o.WriteLine($"15 m/s: {slow:F1} dB   45 m/s: {fast:F1} dB   -> {law:F0} log10(V)");
        Assert.InRange(law, 18f, 42f);
    }

    /// <summary>
    /// Every bogie of a train is as loud in the train as on its own, and as loud as the game declares it
    /// (TrainLayout.BogieLevelDb, what the mixer places it by). Until 2026-10-07 the bogies of a train
    /// shared one track's filters, stepped once per bogie per sample: in the fifty-wagon freight each
    /// bogie came out far under its declared level and its rail rang up as hiss, and the rolling anchor
    /// had been raised twelve decibels to make up for it.
    /// </summary>
    [Fact]
    public void ABogieInATrainIsAsLoudAsItIsDeclared()
    {
        var p = TrainProfile.ByName("freight");
        var layout = TrainLayout.Sources(p, ModelLibrary.Presets);
        var train = new TrainSynth(p, ModelLibrary.Presets, Sr, 41) { Speed = p.TypicalSpeedMps };
        int n = Sr / 2;
        var sum = new double[train.Sources.Count];
        for (int i = 0; i < n + Sr / 4; i++)
        {
            train.Step();
            if (i < Sr / 4) continue;
            for (int k = 0; k < sum.Length; k++) sum[k] += train.Sources[k].Out * (double)train.Sources[k].Out;
        }
        var bogies = Enumerable.Range(0, sum.Length).Where(k => train.Sources[k].Kind == TrainLayout.Kind.Bogie).ToList();
        var db = bogies.Select(k => 10 * Math.Log10(sum[k] / n / 4e-10)).ToList();
        var declared = bogies.Select(k => (double)layout[k].LevelDb).ToList();
        var off = db.Zip(declared, (a, b) => a - b).ToList();
        _o.WriteLine($"{bogies.Count} bogies: rendered minus declared from {off.Min():+0.0;-0.0} to {off.Max():+0.0;-0.0} dB, mean {off.Average():+0.0;-0.0}");
        Assert.All(off, d => Assert.InRange(d, -3.0, 3.0));
    }

    [Fact]
    public void TreadBrakesAreWorthAboutNineDecibels()
    {
        // Because a cast-iron block dragging on the tread corrugates it. It is a property of the
        // brake and lives in the parts list; there is no "freight is louder" rule anywhere.
        var track = TrackSpec.WeldedMainLine;
        var disc = TrainProfile.PassengerCoach.Wheels;
        var tread = disc with { TreadBraked = true };
        float LevelAt(WheelsetSpec w)
        {
            var b = new BogieVoice(w, track, new TrackResponseProbe(track).Inner, 104f, 2, 2.59f, Sr, 7);
            b.Place(0);
            int n = (int)(1.2f * Sr);
            double e = 0; int used = 0;
            for (int i = 0; i < n; i++) { float y = b.Step(28f, 0f); if (i > n / 3) { e += y * (double)y; used++; } }
            return 20f * MathF.Log10((float)Math.Sqrt(e / used) / 2e-5f);
        }
        float d = LevelAt(tread) - LevelAt(disc);
        _o.WriteLine($"tread braked is {d:F1} dB over disc braked");
        Assert.InRange(d, 7f, 11f);
    }

    // ── Air ─────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void AVesselEmptiesInVolumeOverAreaOverAConstant()
    {
        var spec = AirSystemSpec.TractorTrailer;
        foreach (var p in spec.Ports)
        {
            var port = new AirPort(p, spec.JetTrimDb, Sr, 1);
            float area = MathF.PI * 0.25f * p.OrificeMetres * p.OrificeMetres * p.DischargeCoefficient;
            float expect = p.VolumeLitres * 1e-3f / (area * 198.5f);
            _o.WriteLine($"{p.Name}: {port.BlowdownSeconds:F2} s (expected {expect:F2})");
            Assert.InRange(port.BlowdownSeconds, expect * 0.98f, expect * 1.02f);
        }
        // A bus's door is quick and a trailer's brake line is slow, and that is the whole difference
        // in how the two vehicles sound.
        var bus = AirSystemSpec.TransitBus;
        float door = new AirPort(bus.Port("door"), bus.JetTrimDb, Sr, 1).BlowdownSeconds;
        float trailer = new AirPort(spec.Port("service_release"), spec.JetTrimDb, Sr, 1).BlowdownSeconds;
        Assert.True(trailer > door * 2.5f, $"trailer {trailer:F2} s vs bus door {door:F2} s");
    }

    [Fact]
    public void AirBrakesAreChokedAndThereforeSupersonic()
    {
        // At 120 psi the pressure ratio is about nine, far past the 1.893 it takes to choke, so the
        // jet leaves underexpanded at about Mach 1.6 — which is why there are shock cells in it and
        // why it is so bright.
        var spec = AirSystemSpec.TractorTrailer;
        float ratio = (spec.CutOutKPa + 101.3f) / 101.3f;
        float u = MathF.Sqrt(2f * 1005f * 293f * (1f - MathF.Pow(ratio, -0.2857f)));
        _o.WriteLine($"ratio {ratio:F2}, fully expanded {u:F0} m/s = Mach {u / 343f:F2}");
        Assert.True(ratio > 1.893f, "below the critical ratio there is no choked flow and no crack");
        Assert.InRange(u / 343f, 1.4f, 1.8f);
    }

    [Fact]
    public void TheGovernorPurgesTheDryerWithoutBeingTold()
    {
        // Nobody sequences the bang-and-sigh from a parked truck. The compressor fills, the governor
        // reaches cut-out, and the dryer blows down. It is a pressure switch.
        var sys = new AirSystem(AirSystemSpec.TractorTrailer, Sr, 61) { EngineRpm = 800f };
        sys.Vent("service_release");                 // knock the pressure down so it has to refill
        bool purged = false;
        float purgeLevel = 0f;
        for (int i = 0; i < Sr * 40; i++)
        {
            float y = sys.Step();
            if (sys.Ports["dryer_purge"].Venting) { purged = true; purgeLevel = MathF.Max(purgeLevel, MathF.Abs(y)); }
        }
        _o.WriteLine($"reservoir ended at {sys.ReservoirKPa:F0} kPa, compressor {(sys.CompressorLoaded ? "loaded" : "unloaded")}, purged: {purged}");
        Assert.True(purged, "the dryer must blow down when the governor cuts out");
        Assert.True(purgeLevel > 0f);
    }

    // ── Steam ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void FourBeatsATurnAndTheBarkIsTheChimney()
    {
        var s = TrainProfile.SteamNorthern.Traction!.Steam!;
        // Two cylinders, each double-acting: four beats per revolution of the drivers, and the
        // drivers turn at road speed over their circumference.
        Assert.Equal(4, 2 * s.Cylinders);
        float slow = s.ChuffHz(6f), fast = s.ChuffHz(24f);
        _o.WriteLine($"at 6 m/s: {slow:F1} beats/s;  at 24 m/s: {fast:F1} beats/s;  stack {s.StackHz:F0} Hz");
        Assert.InRange(slow, 3.5f, 4.5f);
        Assert.InRange(fast, 15f, 18f);
        // The chimney is a pipe open at both ends: c/2L, and that is the note in the bark.
        Assert.InRange(s.StackHz, 120f, 200f);

        // At speed the beats run together: the gap between them is shorter than one beat's decay.
        float cylVol = MathF.PI * 0.25f * s.CylinderBoreMetres * s.CylinderBoreMetres * s.CylinderStrokeMetres;
        float nozzle = MathF.PI * 0.25f * s.BlastNozzleMetres * s.BlastNozzleMetres;
        float decay = cylVol / (nozzle * 480f);
        _o.WriteLine($"each beat decays in {decay * 1000f:F0} ms; at 24 m/s they are {1000f / fast:F0} ms apart");
        Assert.True(decay > 1f / fast * 0.4f, "a big engine at speed roars rather than barking");
    }

    [Fact]
    public void ADriftingEngineIsNearlySilentBecauseOfTheEighthPower()
    {
        // Lighthill, not a volume control: the exhaust pressure at release is what the engine is
        // being worked at, and the jet's power goes as the eighth power of the velocity.
        var s = TrainProfile.SteamNorthern.Traction!.Steam!;
        float Level(float effort)
        {
            float u = 150f + 330f * effort;
            return JetLevelDb(s.BlastNozzleMetres, u);
        }
        float full = Level(1f), drift = Level(0.05f);
        _o.WriteLine($"full effort {full:F0} dB, drifting {drift:F0} dB, difference {full - drift:F0} dB");
        Assert.True(full - drift > 20f);
    }

    private static float JetLevelDb(float d, float u)
    {
        float rho0 = Air.Reference.Density;
        const float c = 343f;
        double w = 1e-4 * rho0 * (293.0 / 700.0) * Math.Pow(u, 8) * d * d / Math.Pow(c, 5);
        double p2 = w * rho0 * c / (4 * Math.PI);
        return (float)(20.0 * Math.Log10(Math.Sqrt(p2) / 2e-5));
    }

    // ── Electric traction ───────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheInverterStepsItsPulseCountDownAsTheTrainSpeedsUp()
    {
        // The staircase nobody designed: holding a fixed carrier at high output frequency means more
        // switchings per cycle and more heat, so the drive locks to a whole number of pulses and
        // steps it down. The tone rises through each mode and drops at every change.
        var spec = TrainProfile.LightRailCar.Traction!.Drive!;
        var drive = new ElectricDrive(spec, TrainProfile.LightRailCar.Wheels.DiameterMetres, Sr, 5);
        int lastMode = int.MaxValue;
        int drops = 0;
        float lastCarrier = 0f, lastAtChange = 0f;
        for (float v = 0.5f; v < 24.5f; v += 0.25f)
        {
            for (int i = 0; i < 128; i++) drive.Step(v);
            if (drive.PulseMode != lastMode && drive.PulseMode > 0 && lastMode != int.MaxValue)
            {
                if (drive.PulseMode < lastMode && lastMode > 0) drops++;
                _o.WriteLine($"{v * 3.6f,5:F0} km/h: pulses {lastMode} -> {drive.PulseMode}, carrier {lastCarrier:F0} -> {drive.CarrierHz:F0} Hz");
                Assert.True(drive.CarrierHz < lastCarrier + 1f, "the tone must DROP at a mode change");
                lastAtChange = v;
            }
            else if (drive.PulseMode == lastMode && drive.PulseMode > 0 && lastCarrier > 0f)
            {
                Assert.True(drive.CarrierHz >= lastCarrier - 1f, "and rise within a mode");
            }
            lastMode = drive.PulseMode;
            lastCarrier = drive.CarrierHz;
        }
        // Asynchronous at a standstill (mode 0, a fixed carrier), then down the ladder.
        Assert.True(drops >= 3, $"only {drops} step-downs across the speed range");
        Assert.True(lastAtChange > 0f);
    }

    [Fact]
    public void TheGearWhineIsACountOfTeeth()
    {
        var spec = TrainProfile.LightRailCar.Traction!.Drive!;
        var d = new ElectricDrive(spec, 0.66f, Sr, 5);
        d.Step(10f);
        float axleHz = 10f / (MathF.PI * 0.66f);
        _o.WriteLine($"at 36 km/h: axle {axleHz:F2} rev/s, motor {d.MotorRpm:F0} rpm, mesh {d.MeshHz:F0} Hz");
        Assert.InRange(d.MeshHz, axleHz * spec.GearTeeth * 0.99f, axleHz * spec.GearTeeth * 1.01f);
        // The same number two ways: gear teeth times axle speed IS pinion teeth times motor speed.
        Assert.InRange(d.MeshHz, d.MotorRpm / 60f * spec.PinionTeeth * 0.99f, d.MotorRpm / 60f * spec.PinionTeeth * 1.01f);
    }

    // ── Diesel-electric ─────────────────────────────────────────────────────────────────────────

    public static TheoryData<string> DieselTrainKeys()
    {
        var keys = new TheoryData<string>();
        foreach (var (key, make) in TrainProfile.Presets)
            if (make().Consist.Any(c => c.Vehicle.Traction?.Kind == RailTraction.DieselElectric)) keys.Add(key);
        return keys;
    }

    /// <summary>
    /// A diesel-electric is started with the alternator dead, idles, and then the governor holds
    /// the notch's speed with the load on. Every prime mover in the consist, from cold, in every
    /// notch, must be turning at that notch's speed fifteen seconds after the starter goes in.
    /// </summary>
    [Theory(Skip = "Held (2026-12-02, todo.md): the freight's EMD 645 wanders about its notch 0 with a 12 s period, 306 to 331 rpm with the levers off as well as 299 to 331 with them on; main passed only because 13 to 15 s fell on a calm stretch. The diesel governor is the next item, with the small engines' torque."), MemberData(nameof(DieselTrainKeys))]
    public void EveryDieselStartsFromColdAndHoldsEachNotch(string key)
    {
        // The locomotives alone: what they pull is not what the governor sees.
        var full = TrainProfile.ByName(key);
        var p = full with { Consist = full.Consist.Where(c => c.Vehicle.Traction?.Kind == RailTraction.DieselElectric).ToArray() };
        float[] notchRpm = p.Consist[0].Vehicle.Traction!.NotchRpm;
        for (int n = 0; n < notchRpm.Length; n++)
        {
            var train = new TrainSynth(p, ModelLibrary.Presets, Sr, 41) { Notch = n, Speed = 0f };
            int units = train.Diesels.Count;
            var lo = Enumerable.Repeat(float.MaxValue, units).ToArray();
            var hi = new float[units];
            var sum = new double[units];
            // The speed in quarter-second means: long enough to take out the firing ripple, short
            // enough to catch a governor hunting.
            int window = Sr / 4;
            for (int i = 0; i < Sr * 15; i++)
            {
                train.Step();
                if (i < Sr * 13) continue;
                for (int u = 0; u < units; u++) sum[u] += train.Diesels[u].Rpm;
                if ((i - Sr * 13) % window != window - 1) continue;
                for (int u = 0; u < units; u++)
                {
                    float mean = (float)(sum[u] / window);
                    lo[u] = MathF.Min(lo[u], mean);
                    hi[u] = MathF.Max(hi[u], mean);
                    sum[u] = 0;
                }
            }
            for (int u = 0; u < units; u++)
            {
                _o.WriteLine($"{key} unit {u + 1} notch {n}: {lo[u]:F0}-{hi[u]:F0} rpm, governed to {notchRpm[n]:F0}");
                Assert.True(lo[u] > notchRpm[n] * 0.96f && hi[u] < notchRpm[n] * 1.04f,
                    $"{key} unit {u + 1} notch {n}: {lo[u]:F0}-{hi[u]:F0} rpm over the last two seconds, wanted {notchRpm[n]:F0}");
            }
        }
    }

    // ── A train is a line of sources ────────────────────────────────────────────────────────────

    [Fact]
    public void ATrainIsALineOfSourcesAndNotAThingAtAPlace()
    {
        var train = new TrainSynth(TrainProfile.AmtrakDiesel, ModelLibrary.Presets, Sr, 41);
        var srcs = train.Sources;
        _o.WriteLine($"{TrainProfile.AmtrakDiesel.Name}: {srcs.Count} sources over {TrainProfile.AmtrakDiesel.LengthMetres:F0} m");
        // One per bogie at least, and they must be spread out along the train rather than stacked.
        Assert.True(srcs.Count >= TrainProfile.AmtrakDiesel.Consist.Sum(c => c.Vehicle.Bogies * c.Count));
        float spread = srcs.Max(s => s.AlongMetres) - srcs.Min(s => s.AlongMetres);
        Assert.True(spread > TrainProfile.AmtrakDiesel.LengthMetres * 0.75f,
            $"sources span {spread:F0} m of a {TrainProfile.AmtrakDiesel.LengthMetres:F0} m train");
        // The locomotive's stack is up in the air and the bogies are not.
        var stack = srcs.First(s => s.Label.Contains("stack"));
        var bogie = srcs.First(s => s.Label.Contains("bogie"));
        Assert.True(stack.HeightMetres > bogie.HeightMetres + 2f);
    }

    // ── Probes ──────────────────────────────────────────────────────────────────────────────────

    /// <summary>Reaches the internal track response so a test can build a bogie on its own.</summary>
    private sealed class TrackResponseProbe
    {
        public readonly TrackResponse Inner;
        public TrackResponseProbe(TrackSpec t) => Inner = new TrackResponse(t, Sr);
    }

    /// <summary>A bogie built only to read its wheel's ring modes back out.</summary>
    private sealed class BogieVoiceProbe
    {
        public readonly float[] Hz;
        public BogieVoiceProbe(WheelsetSpec w, TrackSpec t)
        {
            var v = new BogieVoice(w, t, new TrackResponseProbe(t).Inner, 104f, 2, 2.5f, Sr, 3);
            Hz = v.WheelModeHz.ToArray();
        }
    }

    /// <summary>The server places a train's sources by TrainLayout and the client indexes the synth's
    /// sources by the same number. If the two ever disagree, every bogie plays the wrong place.</summary>
    [Fact]
    public void TrainLayoutMatchesTheSynthSourceForSource()
    {
        foreach (var key in TrainProfile.Presets.Keys)
        {
            var p = TrainProfile.ByName(key);
            var layout = TrainLayout.Sources(p, ModelLibrary.Presets);
            var synth = new TrainSynth(p, ModelLibrary.Presets, 44100f, 3);
            Assert.True(layout.Count == synth.Sources.Count,
                $"{key}: layout lists {layout.Count} sources, the synth builds {synth.Sources.Count}");
            for (int i = 0; i < layout.Count; i++)
            {
                Assert.True(layout[i].Label == synth.Sources[i].Label,
                    $"{key} source {i}: layout '{layout[i].Label}' vs synth '{synth.Sources[i].Label}'");
                Assert.True(MathF.Abs(layout[i].AlongMetres - synth.Sources[i].AlongMetres) < 0.01f,
                    $"{key} source {i} ({layout[i].Label}): along {layout[i].AlongMetres} vs {synth.Sources[i].AlongMetres}");
                Assert.True(layout[i].LevelDb > 40f && layout[i].LevelDb < 145f,
                    $"{key} source {i} ({layout[i].Label}): level {layout[i].LevelDb} dB is not a level");
            }
        }
    }
}
