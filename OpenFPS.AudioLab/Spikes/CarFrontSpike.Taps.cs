using OpenFPS.Acoustics;
using OpenFPS.Audio.Fmod;
using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.AudioLab.Spikes;

// --engine-taps cruise <preset ...> [speeds=30,40,50,70] [wot]: the stage taps of EngineTapsSpike, on the live voice
// at a steady speed, in the gear and at the throttle the driver picks (or, with wot, the throttle forced to 1 at the
// same speed and gear). Where the dyno table says which stage a load acts on, this says what load the road asks.
public static partial class CarFrontSpike
{
    public static int RunTaps(string[] args)
    {
        var names = args.Where(a => !a.StartsWith("--") && a != "cruise" && !a.Contains('=') && a != "wot").ToList();
        if (names.Count == 0) names.Add("i4_economy");
        var speeds = (Arg(args, "speeds=") ?? "30,40,50,70").Split(',').Select(float.Parse).ToArray();
        bool wot = args.Contains("wot");
        Console.WriteLine("The live voice at a steady speed, the driver's gear and throttle. dB re 20 uPa, unweighted; exhaust stages before the open end are waves in the pipe.");
        Console.WriteLine($"{"preset",-14} {"km/h",4} {"gear",4} {"rpm",5} {"thr",5} {"Nm",6} {"MAP",5} {"load",5}  {"port",6} {"preM",6} {"postM",6} {"direct",6} {"jet",6} {"exh1m",6}  {"inRaw",6} {"intake",6}  {"knock",6} {"thud",6} {"valve",6} {"block",6}");
        foreach (string name in names)
        {
            var v = VehicleProfile.ByName(name);
            foreach (float kmh in speeds)
            {
                float speed = kmh / 3.6f;
                var voice = new EngineVoiceState(v, Rate, 11) { Hearing = LabHearing, TargetSpeed = speed, CompensateLevel = false };
                if (wot) voice.ThrottleOverride = 1f;
                voice.PlaceAtSpeed(speed);
                voice.Revive();
                var taps = new EngineTaps();
                voice.Engine.Lab = new LabLevers { ImpactSpeed = LabOn("LAB_IMPACT"), WallHeat = LabOn("LAB_WALL"), Taps = taps };
                var fb = new float[Block]; var rb = new float[Block];
                int warm = (int)(3f * Rate / Block), meas = (int)(2f * Rate / Block);
                double tq = 0, thr = 0; long n = 0;
                for (int b = 0; b < warm + meas; b++)
                {
                    if (b == warm) taps.Clear();
                    voice.SetListener(new System.Numerics.Vector3(7.5f, 1.2f, 0f));
                    voice.Produce();
                    voice.Consume(rb);
                    if (b >= warm) { tq += voice.Engine.Torque; thr += voice.Engine.Throttle; n++; }
                }
                double c = Math.Max(1, taps.Samples);
                string D(double s) => taps.Db(s).ToString("F1").PadLeft(6);
                Console.WriteLine($"{name,-14} {kmh,4:F0} {voice.Driveline.Gear,4} {voice.Engine.Rpm,5:F0} {thr / n,5:F2} {tq / n,6:F0} {taps.Charge / c / 1e5,5:F2} {taps.Load / c,5:F2}  "
                                + $"{D(taps.Port)} {D(taps.BeforeMuffler)} {D(taps.AfterMuffler)} {D(taps.Direct)} {D(taps.Jet)} {"-",6}  {D(taps.IntakeRaw)} {D(taps.Intake)}  "
                                + $"{D(taps.Knock)} {D(taps.Thud)} {D(taps.Valves)} {D(taps.Block)}");
            }
        }
        return 0;
    }
}
