using System.Numerics;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Pneumatics;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The truck's air split (docs/TRAILER.md section 4 and stage 6): one pressure model on the tractor with
/// its own quick-release valve, spring brakes and dryer purge; the 26 L service chambers move to the
/// trailer's voice at its tandem; a bobtail has no service release; and the split sums to the old
/// single-voice air power to within the independent noise streams.
/// </summary>
public class TrailerAirTests
{
    private readonly ITestOutputHelper _o;
    public TrailerAirTests(ITestOutputHelper o) => _o = o;

    private const int Rate = 44100;
    private const int Block = 64;

    [Fact]
    public void ABobtailTruckHasOnlyItsOwnAirPorts()
    {
        var truck = VehicleProfile.ByName("diesel_truck");
        Assert.Equal("tractor", truck.AirSystem);
        var spec = ModelLibrary.Air(truck.AirSystem!);
        Assert.Equal(new[] { "tractor_release", "parking", "dryer_purge" },
            spec.Ports.Select(p => p.Name).ToArray());
        Assert.DoesNotContain(spec.Ports, p => p.Name == "service_release");
        Assert.Equal("air:truck_dual", VehicleProfile.HornFor(truck));

        // The shared ports keep every volume, orifice and valve level the old combined system had.
        var old = AirSystemSpec.TractorTrailer;
        foreach (var port in spec.Ports)
        {
            var was = old.Port(port.Name);
            Assert.Equal(was.OrificeMetres, port.OrificeMetres);
            Assert.Equal(was.VolumeLitres, port.VolumeLitres);
            Assert.Equal(was.MufflerAbsorption, port.MufflerAbsorption);
            Assert.Equal(was.MufflerCornerHz, port.MufflerCornerHz);
            Assert.Equal(was.ValveClackDb, port.ValveClackDb);
        }

        var voice = new EngineVoiceState(truck, Rate, 7);
        Assert.NotNull(voice.Air);
        Assert.False(voice.Air!.Ports.ContainsKey("service_release"));
        Assert.Equal(new[] { "dryer_purge", "parking", "tractor_release" },
            voice.Air.Ports.Keys.OrderBy(k => k).ToArray());
    }

    [Fact]
    public void TheTrailerServicePortSitsAtTheTandem()
    {
        var profile = TrailerProfile.ByName("dry_van_48");
        var port = profile.ServiceReleasePort;
        Assert.Equal("service_release", port.Name);
        // The old 12.0 m guess is replaced by the tandem's actual place behind the trailer's nose.
        Assert.Equal(TrailerGeometry.NoseZ - TrailerGeometry.TandemCentreZ, port.AlongMetres, 4);
        Assert.Equal(TrailerGeometry.TandemCentreZ, TrailerGeometry.NoseZ - port.AlongMetres, 4);
        Assert.Equal(-0.9f, profile.ServiceReleaseLocal.X);
        Assert.Equal(0.75f, profile.ServiceReleaseLocal.Y);
        Assert.Equal(TrailerGeometry.TandemCentreZ, profile.ServiceReleaseLocal.Z, 5);
        Assert.Equal(26f, port.VolumeLitres);
        Assert.Equal(0.0105f, port.OrificeMetres);
        Assert.Equal(90f, port.ValveClackDb);

        var voice = TrailerVoiceTests.Make();
        Assert.Equal(profile.ServiceReleaseLocal, voice.ServiceReleaseLocal);
        Assert.Equal(0f, voice.ServiceRelease.PressureKPa);
        Assert.Equal(profile.ServiceReleasePort.AlongMetres, voice.ServiceRelease.Spec.AlongMetres);
    }

    /// <summary>Runs the old one-voice air system and the split tractor plus trailer ports through the
    /// same braking profile, powers both over time, and states the measured difference.</summary>
    [Fact]
    public void TractorAndTrailerPortsSumToTheOldSingleVoiceAirPower()
    {
        static float[] SpeedTrace(float seconds)
        {
            // 0-1 s cruise, 1-3 s brake to rest, 3-5 s held, 5-8 s pull away.
            int n = (int)(seconds * Rate / Block) + 1;
            var trace = new float[n];
            for (int b = 0; b < n; b++)
            {
                float t = b * Block / (float)Rate;
                trace[b] = t < 1f ? 12f
                         : t < 3f ? 12f * (1f - (t - 1f) / 2f)
                         : t < 5f ? 0f
                         : MathF.Min(12f, (t - 5f) * 4f);
            }
            return trace;
        }

        var oldSpec = AirSystemSpec.TractorTrailer;
        var newSpec = AirSystemSpec.Tractor;
        var trailer = TrailerProfile.ByName("dry_van_48");
        var trace = SpeedTrace(8f);
        var oldAir = new AirSystem(oldSpec, Rate, 61) { EngineRpm = 0f };
        var tractorAir = new AirSystem(newSpec, Rate, 61) { EngineRpm = 0f };
        var trailerPort = new AirPort(trailer.ServiceReleasePort, trailer.AirJetTrimDb, Rate, 47);
        var oldEvents = new AirEventState();
        var newEvents = new AirEventState();
        double oldPower = 0, newPower = 0;
        var oldWindows = new List<double>();
        var newWindows = new List<double>();
        double oldWindow = 0, newWindow = 0;
        int windowSamples = 0;
        int oldVents = 0, newVents = 0;
        for (int b = 0; b < trace.Length; b++)
        {
            float speed = trace[b];
            AirEvents.Update(ref oldEvents, speed, Block / (float)Rate, false, out var oldActs);
            AirEvents.Update(ref newEvents, speed, Block / (float)Rate, false, out var newActs);
            if (oldActs.ServiceRelease > 0f) { oldAir.Vent("service_release", oldActs.ServiceRelease); oldVents++; }
            if (newActs.ServiceRelease > 0f)
            {
                tractorAir.Spend(AirSystemSpec.TrailerServiceRelease.VolumeLitres);
                trailerPort.Vent(AirSystemSpec.Tractor.CutOutKPa * newActs.ServiceRelease);
                newVents++;
            }
            for (int i = 0; i < Block; i++)
            {
                float yOld = oldAir.Step();
                oldPower += (double)yOld * yOld;
                oldWindow += (double)yOld * yOld;

                float yNew = tractorAir.Step();
                trailerPort.Step();
                yNew += trailerPort.Out;
                newPower += (double)yNew * yNew;
                newWindow += (double)yNew * yNew;
                if (++windowSamples == Rate / 100)
                {
                    oldWindows.Add(oldWindow); newWindows.Add(newWindow);
                    oldWindow = newWindow = 0; windowSamples = 0;
                }
            }
        }
        Assert.Equal(1, oldVents);
        Assert.Equal(1, newVents);
        float oldDb = 10f * MathF.Log10((float)Math.Max(1e-12, oldPower));
        float newDb = 10f * MathF.Log10((float)Math.Max(1e-12, newPower));
        _o.WriteLine($"old single voice {oldDb:F3} dB, split tractor + trailer {newDb:F3} dB, "
                   + $"difference {newDb - oldDb:+0.000;-0.000} dB");
        // Same volume, orifice, valve and pressure; only the independent noise streams differ.
        Assert.InRange(MathF.Abs(newDb - oldDb), 0f, 0.25f);
        // The same windows carry the release at the same time.
        static int HalfWay(List<double> windows)
        {
            double total = windows.Sum(), acc = 0;
            for (int w = 0; w < windows.Count; w++)
            {
                acc += windows[w];
                if (acc >= 0.5 * total) return w;
            }
            return windows.Count - 1;
        }
        int oldAt = HalfWay(oldWindows), newAt = HalfWay(newWindows);
        _o.WriteLine($"power half-way at window {oldAt} old, {newAt} split (10 ms windows)");
        Assert.True(Math.Abs(oldAt - newAt) <= 2, "the split release moved in time");
    }

    [Fact]
    public void TheTrailerVoiceReleasesItsServiceChambersOnABrakeRelease()
    {
        var voice = new TrailerVoiceState(TrailerProfile.ByName("dry_van_48"), Rate, 11)
        {
            TargetSpeed = 12f,
            BodyMix = 0f,
        };
        var buf = new float[Block];
        // Cruise to establish the speed history, brake to a stop holding the pedal, then pull away.
        int chunks = (int)(8f * Rate / Block);
        float peak = 0f;
        for (int c = 0; c < chunks; c++)
        {
            float t = c * Block / (float)Rate;
            voice.TargetSpeed = t < 1f ? 12f
                              : t < 3f ? 12f * (1f - (t - 1f) / 2f)
                              : t < 5f ? 0f
                              : MathF.Min(12f, (t - 5f) * 4f);
            voice.Render(buf);
            if (voice.ServiceRelease.Venting) peak = MathF.Max(peak, voice.ServiceRelease.PressureKPa);
        }
        Assert.Equal(1, voice.ServiceRelease.Opened);
        Assert.True(peak > AirSystemSpec.Tractor.CutInKPa,
            $"the trailer service chambers only reached {peak:F0} kPa");

        // Steady drive does not vent again.
        int opened = voice.ServiceRelease.Opened;
        voice.TargetSpeed = 12f;
        for (int c = 0; c < Rate * 2 / Block; c++) voice.Render(buf);
        Assert.Equal(opened, voice.ServiceRelease.Opened);
    }
}
