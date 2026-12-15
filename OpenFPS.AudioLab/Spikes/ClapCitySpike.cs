using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Fmod;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Client.Core;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Sound;
using OpenFPS.Materials;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --clap-city [out=DIR] [root=DIR/] [at=x,y,z] [yaw=DEG] [claps=4] [debug]: your own /clap in a room of the city
/// map through the whole client path (the map as the client gets it, ClientAudioSystem over the FmodAudioProvider,
/// its worker and Steam Audio, WorldAudioPlayer.Receive as the server's event arrives), by default where Cody
/// clapped in Selby House's ground-floor lobby on 2026-10-17 (game x 15.17, z 157.07, feet on the tiles).
/// Reports per clap the two ears' level and coherence in the room's early part (6-80 ms) and its tail
/// (80-400 ms, 400-1200 ms), per octave and broadband: a tail whose ears agree at every frequency is one channel
/// in both ears, the "reverb is mono" Cody heard. Also how the listener's traced stage plays its tail, and how
/// late each clap reached the capture after it was received (the mixer's own latency included).
/// Writes DIR/capture-float.wav.
/// </summary>
public static class ClapCitySpike
{
    private static readonly OpenFPS.Sound.Hearing.HearingSettings LabHearing = OpenFPS.Sound.Hearing.HearingSettings.FromEnvironment();

    private static readonly (float Lo, float Hi)[] Octaves = { (177f, 354f), (354f, 707f), (707f, 1414f), (1414f, 2828f), (2828f, 5657f) };

    public static int Run(string[] args)
    {
        string outDir = Arg(args, "out") ?? "/tmp/openfps-clap-city";
        string root = Arg(args, "root") ?? AppContext.BaseDirectory;
        int claps = int.TryParse(Arg(args, "claps"), out int c) ? c : 4;
        var feet = new Vector3(15.17f, 0.05f, 157.07f);
        if (Arg(args, "at") is { } at)
        {
            var p = at.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            feet = new Vector3(p[0], p[1], p[2]);
        }
        float yawDeg = float.TryParse(Arg(args, "yaw"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float y) ? y : 0f;
        Directory.CreateDirectory(outDir);
        AcousticRegistry.Initialize();
        if (!args.Contains("debug")) Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();

        var snapshot = OpenFPS.AudioLab.Spikes.PathProbeSpike.LoadAsClient(root, "city");
        var world = new ClientWorldState();
        world.Clear(new Vector3(4000, 400, 4000));
        foreach (var e in snapshot.Entities.Values) world.RegisterDefinition(e.Definition, deferAcoustics: true);
        world.SetAcousticMap(snapshot.AcousticMap!);
        if (args.Contains("volumes")) ReportVolumes(snapshot.AcousticMap!);

        string wav = Path.Combine(outDir, "capture-float.wav");
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE", wav);
        System.Environment.SetEnvironmentVariable("OPENFPS_AUDIO_CAPTURE_FLOAT", "1");
        var provider = new FmodAudioProvider { Hearing = LabHearing };
        var facade = new AudioEngineFacade(provider);
        string sounds = LabPaths.Sounds();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        facade.InitializeSteppedByHand(sounds);
        if (!facade.IsInitialized) { Console.WriteLine("FAIL: provider init failed"); return 1; }
        // The tap starts with the mixer: a clap's place in the capture against when it was received.
        double tapStart = clock.Elapsed.TotalSeconds;
        var player = new LocalPlayerState();
        var mapping = new SoundMappingService(player);
        mapping.Initialize(sounds);
        var beacons = BeaconPreferences.InMemory();
        foreach (var category in Beacons.Categories) beacons.Set(category, false);
        world.Clock = facade.Clock; world.Hearing = facade.Hearing;
        var audio = new ClientAudioSystem(facade, mapping, player, () => clock.Elapsed.TotalSeconds, beacons: beacons);
        const int Self = 990_002;
        audio.WorldAudio.Sounds.SelfId = Self;
        audio.WorldAudio.Sounds.Self = () => (player.Position, player.Rotation);

        player.Position = feet;
        player.Yaw = yawDeg * MathF.PI / 180f;
        player.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, player.Yaw);
        var received = new List<double>();
        void Pump(double seconds)
        {
            var until = clock.Elapsed.TotalSeconds + seconds;
            while (clock.Elapsed.TotalSeconds < until)
            {
                audio.Update(world.GetSnapshot());
                facade.StepByHand();
                Thread.Sleep(4);
            }
        }
        // click: a 5 ms knock in the clap's place, whose own length cannot stand in for the room's answer.
        bool click = Arg(args, "sound") == "click";
        // As the server sends /clap (CommandHandler.HandleClap): in front of the chest, on the body.
        var forward = Vector3.Transform(Vector3.UnitZ, player.Rotation);
        WorldAudioEvent Clap(int seed) => new()
        {
            SourceEntityId = Self, Label = "clap", Seed = seed,
            Sounds = new List<TransientSound> { new TransientSound
            {
                Character = SoundCharacter.Knock, Position = feet + new Vector3(0, 1.25f, 0) + forward * 0.3f,
                OnBody = true, BodyOffset = new Vector3(0f, 1.25f, 0.3f), LevelDb = Applause.SingleClapDb,
                SynthKey = click ? "" : Applause.ClapKey, Hz = 1200f, DecaySeconds = click ? 0.005f : 0.15f, Noisiness = 1f,
            } },
        };
        // busy: the binaural pool as a street of traffic leaves it (a few free, under the reserve) while the room's
        // bus is made, then given back, as walking in from the street did on 2026-10-17.
        // busy=hold: held through the claps too, as on a street that stays busy.
        double spacing = double.TryParse(Arg(args, "spacing"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sp) ? sp : 2.2;
        bool hold = args.Contains("busy=hold"), busy = hold || args.Contains("busy");
        try
        {
            if (busy)
            {
                provider.HoldBinauralVoicesForLab(8);
                Pump(3.0);
                if (!hold) provider.ReleaseHeldBinauralVoicesForLab();
                Console.WriteLine($"  the room's bus was made with 8 binaural voices free{(hold ? ", and they stay held" : "")}");
            }
            if (Arg(args, "from") is { } fr)
            {
                // Settle somewhere else first, then walk in: the tail must follow the move.
                var q = fr.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                player.Position = new Vector3(q[0], q[1], q[2]);
                Pump(10.0);
                player.Position = feet;
                Pump(double.TryParse(Arg(args, "delay"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double dl) ? dl : 3.0);
            }
            else Pump(12.0);
            Console.WriteLine($"  before: {provider.DescribeListenerStage()}");
            for (int k = 0; k < claps; k++)
            {
                received.Add(clock.Elapsed.TotalSeconds - tapStart);
                audio.WorldAudio.Receive(Clap(k + 1), provider.Clock.Now);
                Pump(0.3);
                if (k == 0) Console.WriteLine($"  clap 1 + 0.3 s: {provider.DescribeListenerStage()}");
                Pump(Math.Max(0.1, spacing - 0.3));
            }
            Pump(0.5);
            if (args.Contains("tail")) ReportTail(provider);
        }
        finally { facade.Dispose(); }
        int rc = Measure(wav, received) | Early(wav, received);
        if (args.Contains("tail")) MeasureTail(wav, received);
        return rc;
    }

    /// <summary>Every enclosed room's volume and, at the late field's start (250 ms), how many echoes a second its
    /// walls give (Kuttruff: N(t) = 4 pi c^3 t^2 / V) and its mixing time (Lindau: 0.0117 V + 50.1 ms), against
    /// the 2,000 a second where a room's response is Gaussian noise for the ear.</summary>
    private static void ReportVolumes(OpenFPS.Acoustics.AcousticMap map)
    {
        var rooms = map.Regions.Values.Where(r => r.IsIndoor).Select(r => (r.FriendlyName, V: (double)OpenFPS.Acoustics.RoomAcoustics.Volume(r))).Where(r => r.V > 0).OrderByDescending(r => r.V).ToList();
        double Echoes(double v) => 4 * Math.PI * 343.0 * 343.0 * 343.0 * 0.25 * 0.25 / v;
        Console.WriteLine($"  {rooms.Count} enclosed rooms; volume m3 / echoes a second at 250 ms / mixing time ms, largest ten and smallest:");
        foreach (var r in rooms.Take(10).Concat(rooms.TakeLast(2)))
            Console.WriteLine($"    {r.FriendlyName}: {r.V:F0} / {Echoes(r.V):F0} / {0.0117 * r.V + 50.1:F0}");
        Console.WriteLine($"  rooms under 2,000 echoes a second at 250 ms: {rooms.Count(r => Echoes(r.V) < 2000)}; median volume {rooms[rooms.Count / 2].V:F0}");
    }

    /// <summary>The listener's last trace: what it cost and how long its played tail is.</summary>
    private static void ReportTail(FmodAudioProvider provider)
    {
        var (run, extract, smooth) = provider.Traced.Timings();
        var tr = provider.Traced.Listener;
        Console.WriteLine($"  trace: simulator {run:F1} ms, extract {extract:F1} ms, smooth {smooth:F1} ms; runs {tr?.Runs}; field {tr?.DiffuseLate?.Partitions} blocks of {DiffuseLateNoise.Block}; energy {tr?.DiffuseLate?.Energy:E2}");
        if (tr?.Smooth is { } sm)
        {
            // The averaged energy per octave band and 0.25 s cell (dB re the cell at 0.25 s), as the tail is built from.
            if (sm.Carry is { } cy)
                Console.WriteLine("  decay carried on past the trace, per band (from s, dB a second): " + string.Join(" ", cy.Select(c => c.On ? $"{(double)c.From / sm.SampleRate:F2}s/{-20 * Math.Log10(Math.E) * c.Rate * sm.SampleRate:F0}" : "off")));
            double[] at = { 0.25, 0.5, 0.75, 1.0, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0, 4.0 };
            Console.WriteLine("  band energy dB re band's 0.25 s cell, at " + string.Join(" ", at.Select(t => $"{t:F2}s")));
            int cell = sm.SampleRate / 4 / SmoothTail.Frame;
            for (int b = 0; b < SmoothTail.Bands; b++)
            {
                double Cell(double t)
                {
                    int f0 = (int)(t * sm.SampleRate / SmoothTail.Frame) - cell / 2, f1 = f0 + cell;
                    if (f1 > sm.Frames) return double.NaN;
                    double e = 0; for (int f = Math.Max(0, f0); f < f1; f++) e += sm.OmniEnergy(b, f);
                    return e;
                }
                double r = Cell(0.25);
                Console.WriteLine($"    band {b} ({(b == 0 ? 0 : SmoothTail.EdgesHz[b - 1]):F0}-{(b < SmoothTail.EdgesHz.Length ? SmoothTail.EdgesHz[b] : 22050):F0} Hz): " + string.Join(" ", at.Select(t => { double c = Cell(t); return double.IsNaN(c) ? "   n/a" : $"{10 * Math.Log10(c / r + 1e-30),6:F1}"; })));
            }
        }
    }

    /// <summary>Per clap, the tail's level in 100 ms windows at the times Cody asked about (seconds after the clap's onset), dB, 150 Hz-8 kHz.</summary>
    private static void MeasureTail(string path, List<double> received)
    {
        var (l, r, sr) = ClapRoomSpike.ReadStereo(path);
        double[] times = { 0.4, 0.8, 1.2, 2.0, 3.0, 4.0, 5.0 };
        Console.WriteLine("  tail level dB per clap at " + string.Join(" ", times.Select(t => $"{t:F1}s")));
        foreach (double t in received)
        {
            int from = (int)(t * sr), to = Math.Min(l.Length, from + sr);
            double pk = 0; for (int i = from; i < to; i++) pk = Math.Max(pk, Math.Abs(l[i]) + Math.Abs(r[i]));
            if (pk < 1e-4) continue;
            int on = -1; for (int i = from; i < to; i++) if (Math.Abs(l[i]) + Math.Abs(r[i]) >= 0.3 * pk) { on = i; break; }
            var cells = new List<string>();
            foreach (double tt in times)
            {
                int i0 = on + (int)((tt - 0.05) * sr), i1 = Math.Min(l.Length, on + (int)((tt + 0.05) * sr));
                if (i1 - i0 < 512) { cells.Add("   n/a"); continue; }
                var hl = ClapRoomSpike.Band(l, i0, i1, 150f, 8000f, sr); var hr = ClapRoomSpike.Band(r, i0, i1, 150f, 8000f, sr);
                double e = 0; for (int i = 0; i < hl.Length; i++) e += hl[i] * hl[i] + hr[i] * hr[i];
                cells.Add($"{10 * Math.Log10(e / (2.0 * hl.Length) + 1e-20),6:F1}");
            }
            Console.WriteLine("    " + string.Join(" ", cells));
        }
    }

    /// <summary>Each clap found after it was received, and its room's two ears.</summary>
    private static int Measure(string path, List<double> received)
    {
        var (l, r, sr) = ClapRoomSpike.ReadStereo(path);
        if (l.Length == 0) { Console.WriteLine($"  FAIL: nothing in {path}"); return 1; }
        Console.WriteLine("  clap | late ms | window       |  L dB   R dB | r0 broadband | IACC per octave 250 500 1k 2k 4k");
        int found = 0;
        foreach (double t in received)
        {
            int from = (int)(t * sr), to = Math.Min(l.Length, from + sr);
            double pk = 0; for (int i = from; i < to; i++) pk = Math.Max(pk, Math.Abs(l[i]) + Math.Abs(r[i]));
            if (pk < 1e-4) { Console.WriteLine($"  {found + 1,4} | none within a second of being received"); continue; }
            int on = -1; for (int i = from; i < to; i++) if (Math.Abs(l[i]) + Math.Abs(r[i]) >= 0.3 * pk) { on = i; break; }
            found++;
            foreach (var (name, a, b) in new[] { ("direct 0-6", 0.0, 0.006), ("early 6-80", 0.006, 0.08), ("tail 80-400", 0.08, 0.4), ("tail 400-1200", 0.4, 1.2) })
            {
                int i0 = on + (int)(a * sr), i1 = Math.Min(l.Length, on + (int)(b * sr));
                if (i1 - i0 < 64) continue;
                double el = 0, er = 0, lr = 0;
                var hl = ClapRoomSpike.Band(l, i0, i1, 150f, 8000f, sr); var hr = ClapRoomSpike.Band(r, i0, i1, 150f, 8000f, sr);
                for (int i = 0; i < hl.Length; i++) { el += hl[i] * hl[i]; er += hr[i] * hr[i]; lr += hl[i] * hr[i]; }
                var bands = string.Join(" ", Octaves.Select(o => ClapRoomSpike.Iacc(ClapRoomSpike.Band(l, i0, i1, o.Lo, o.Hi, sr), ClapRoomSpike.Band(r, i0, i1, o.Lo, o.Hi, sr)).ToString("F2")));
                Console.WriteLine($"  {found,4} | {(on - from) * 1000.0 / sr,7:F0} | {name,-12} | {10 * Math.Log10(el / (i1 - i0) + 1e-20),5:F1} {10 * Math.Log10(er / (i1 - i0) + 1e-20),6:F1} | {lr / Math.Sqrt(el * er + 1e-30),12:F2} | {bands}");
            }
        }
        return found == 0 ? 1 : 0;
    }

    /// <summary>
    /// The first 80 ms after each sound, per octave: the energy of 6-30 and 30-80 ms in dB against that of
    /// 0-6 ms (the sound and its floor), both ears summed, mean over the sounds; then the broadband energy in
    /// 2 ms steps. With sound=click the sound is over in 5 ms, so what follows is the room's.
    /// </summary>
    private static int Early(string path, List<double> received)
    {
        var (l, r, sr) = ClapRoomSpike.ReadStereo(path);
        var bands = new[] { (141f, 354f), (354f, 707f), (707f, 1414f), (1414f, 2828f), (2828f, 5657f), (150f, 8000f) };
        var sum = new double[bands.Length, 3]; int n = 0;
        var step = new double[40]; double direct = 0;
        foreach (double t in received)
        {
            int from = (int)(t * sr), to = Math.Min(l.Length, from + sr);
            double pk = 0; for (int i = from; i < to; i++) pk = Math.Max(pk, Math.Abs(l[i]) + Math.Abs(r[i]));
            if (pk < 1e-4) continue;
            int on = -1; for (int i = from; i < to; i++) if (Math.Abs(l[i]) + Math.Abs(r[i]) >= 0.3 * pk) { on = i; break; }
            int a0 = Math.Max(0, on - (int)(0.03 * sr)), b0 = Math.Min(l.Length, on + (int)(0.1 * sr));
            if (b0 - a0 < sr / 20) continue;
            n++;
            for (int b = 0; b < bands.Length; b++)
            {
                var bl = ClapRoomSpike.Band(l, a0, b0, bands[b].Item1, bands[b].Item2, sr);
                var br = ClapRoomSpike.Band(r, a0, b0, bands[b].Item1, bands[b].Item2, sr);
                double E(double x, double y)
                {
                    double e = 0; int i0 = on - a0 + (int)(x * sr), i1 = Math.Min(bl.Length, on - a0 + (int)(y * sr));
                    for (int i = Math.Max(0, i0); i < i1; i++) e += bl[i] * bl[i] + br[i] * br[i];
                    return e;
                }
                double d = E(-0.0005, 0.006);
                sum[b, 0] += E(0.006, 0.030) / d; sum[b, 1] += E(0.030, 0.080) / d;
            }
            for (int i = on - sr / 2000; i < on + (int)(0.006 * sr); i++) direct += l[i] * (double)l[i] + r[i] * (double)r[i];
            for (int k = 0; k < step.Length; k++)
                for (int i = on + (int)(k * 0.002 * sr); i < on + (int)((k + 1) * 0.002 * sr) && i < l.Length; i++) step[k] += l[i] * (double)l[i] + r[i] * (double)r[i];
        }
        if (n == 0) return 1;
        Console.WriteLine("  early energy against the sound's 0-6 ms, dB, mean over the sounds:    6-30 ms   30-80 ms");
        string[] names = { "141-354", "354-707", "707-1.4k", "1.4k-2.8k", "2.8k-5.7k", "150-8000" };
        for (int b = 0; b < bands.Length; b++)
            Console.WriteLine($"  {names[b],39} Hz {10 * Math.Log10(sum[b, 0] / n + 1e-12),9:F1} {10 * Math.Log10(sum[b, 1] / n + 1e-12),9:F1}");
        Console.WriteLine("  broadband energy in 2 ms steps against the sound's 0-6 ms (dB), 0-80 ms:");
        for (int row = 0; row < 4; row++)
        {
            var line = new System.Text.StringBuilder($"    {row * 20,3}-{row * 20 + 18,3} ms:");
            for (int k = row * 10; k < row * 10 + 10; k++) line.Append($" {10 * Math.Log10(step[k] / direct + 1e-12),6:F1}");
            Console.WriteLine(line);
        }
        return 0;
    }

    private static string? Arg(string[] args, string key)
    {
        foreach (var a in args) if (a.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) return a[(key.Length + 1)..];
        return null;
    }
}
