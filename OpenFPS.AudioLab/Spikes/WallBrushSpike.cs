using System.Globalization;
using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Networking;
using OpenFPS.Materials;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;
using OpenFPS.Sound.Hearing;
using OpenFPS.Physics;
using OpenFPS.Server.Core;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --wall-brush map=city at=E,N,H heading=DEG [ticks=120] [stop=TICK] [sprint] [out=DIR] [name=STEM]
///
/// A walk held into a wall at a slant by the client's own physics over the map as a client holds it, and the sleeve's
/// brush it makes (WallBrush): each tick's contact resolved as the bumps resolve it, the slide's key, and its slip.
/// The slide is rendered as the game's contact voice plays it (ContactVoiceState: its head, then the solver dragged
/// at the slip, followed over 50 ms), held and let go as the client world holds it, and written as the mixer plays it,
/// its headroom given back, heard inside its reference distance as the sleeve is.
/// </summary>
public static class WallBrushSpike
{
    private const int Rate = ContactSolver.SampleRate;

    private static string? Arg(string[] args, string name) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string mapId = Arg(args, "map") ?? "city";
        if (!WalkPairSpike.Load(mapId, out var maps)) return 1;
        maps.TryGetMap(mapId, out var ecs, out _, out _, out _);
        maps.TryGetMapData(mapId, out var data);
        var f = (Arg(args, "at") ?? "0,0,0").Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        var start = PlayerCoordinates.ToWorld(f[0], f[1], f[2]);
        float yaw = float.Parse(Arg(args, "heading") ?? "0", CultureInfo.InvariantCulture) * MathF.PI / 180f;
        int ticks = int.Parse(Arg(args, "ticks") ?? "120", CultureInfo.InvariantCulture);
        int stopAt = int.Parse(Arg(args, "stop") ?? int.MaxValue.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
        bool sprint = args.Contains("sprint");
        string outDir = Arg(args, "out") ?? Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
                                                         ".cache", "openfps-build", "wall-brush");
        string stem = Arg(args, "name") ?? $"brush-{mapId}";
        Directory.CreateDirectory(outDir);

        var (_, snap) = GeometryParitySpike.ClientSnapshots(EntityDefinitionFactory.StaticDefinitions(ecs), data.TileMetres);
        var state = new LocalPlayerState { Position = start, Yaw = yaw, Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0, 0) };
        var physics = new ClientPhysicsSystem(state, new SpatialService()) { OwnEntityId = -2, MapMin = data.WalkMin, MapMax = data.WalkMax };
        var brush = new WallBrush();

        float dt = PhysicsConstants.FixedDeltaTime;
        int tickSamples = (int)MathF.Round(dt * Rate);
        var pascals = new List<float>();
        var block = new float[tickSamples];
        LooseContacts.Slide? slide = null;
        string? key = null;
        float slip = 0f, said = 0f;
        double saidAt = double.NegativeInfinity;
        int headAt = 0;
        var solving = new System.Diagnostics.Stopwatch();
        int solvedSamples = 0;
        for (int tick = 1; tick <= ticks; tick++)
        {
            double now = tick * dt;
            var input = new ClientInputUpdate { SequenceId = tick, DeltaTime = dt, Sprint = sprint, MoveDirection = tick > 15 && tick < stopAt ? Vector3.UnitZ : Vector3.Zero };
            var contact = physics.Predict(input, snap, dt);
            var first = WallBumps.Resolve(contact, snap, state.EyeHeight, out var firstStruck);
            var second = WallBumps.Resolve(physics.SecondContact, snap, state.EyeHeight, out var secondStruck);
            var b = brush.Update(first ?? second, first != null ? firstStruck : secondStruck, state.Velocity, now);
            if (b is { } on)
            {
                if (on.Key != key)
                {
                    key = on.Key;
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    slide = LooseContacts.Begin(key);
                    headAt = 0;
                    slip = slide?.StartSlip ?? 0f;
                    Console.WriteLine($"  {tick,4} new slide on #{on.EntityId} {(first ?? second)?.EntityId} {(first != null ? firstStruck : secondStruck).Material}: " +
                                      $"level {slide?.LevelDb:F1} dB at 1 m, crest {slide?.CrestDb:F1} dB, {clock.Elapsed.TotalMilliseconds:F0} ms to begin; {key}");
                }
                said = on.Slip;
                saidAt = now;
            }
            if (tick % 10 == 0 || b != null && tick % 5 == 0)
                Console.WriteLine($"  {tick,4} at {PlayerCoordinates.Format(state.Position)} speed {new Vector2(state.Velocity.X, state.Velocity.Z).Length():F2} m/s" +
                                  (contact is { } c ? $", held off #{c.EntityId} intent {c.Intent:F2}" : "") + (b is { } x ? $", brush slip {x.Slip:F2}" : ""));

            if (slide == null) continue;
            double quiet = now - saidAt;
            if (quiet > WallBrush.HeldSeconds + ClientWorldState.SlideLingerSeconds) { slide = null; key = null; continue; }
            float target = quiet >= WallBrush.HeldSeconds ? 0f : said;
            slip += (target - slip) * (1f - MathF.Exp(-dt / OpenFPS.Audio.Fmod.ContactVoiceState.SlipSeconds));
            slide.Solver.Drag(slip);
            for (int i = 0; i < tickSamples; i++)
                block[i] = headAt < slide.Head.Length ? slide.Head[headAt++] : float.NaN;
            int solved = Array.FindIndex(block, float.IsNaN);
            if (solved >= 0)
            {
                solving.Start();
                slide.Solver.Render(block.AsSpan(solved));
                solving.Stop();
                solvedSamples += tickSamples - solved;
            }
            pascals.AddRange(block);
        }
        if (pascals.Count == 0) { Console.WriteLine("  no brush"); return 1; }

        var p = pascals.ToArray();
        float declared = ScrapeRollSpike.LoudestSecondDb(p);
        var hearing = HearingSettings.FromEnvironment();
        var pcm = new float[p.Length];
        // The voice renders with the slide's headroom and the world gives back what passes the shared one
        // (PhysicalVoiceState.HeadroomGain), so the file is the shared headroom under full scale, as the mixer plays it.
        float fullScale = 20e-6f * MathF.Pow(10f, (declared + VehicleProfile.PeakHeadroomDb) / 20f);
        float gain = hearing.Place(declared).Gain / fullScale;
        for (int i = 0; i < p.Length; i++) pcm[i] = p[i] * gain;
        int zeros = p.Count(v => v == 0f);
        if (solvedSamples > 0)
            Console.WriteLine($"  the solver took {solving.Elapsed.TotalMilliseconds / (solvedSamples * 1000.0 / Rate) * 100:F1} % of one core while it played");
        Console.WriteLine($"\n  {p.Length / (float)Rate:F2} s of brush, loudest second {declared:F1} dB at 1 m, {zeros} samples exactly silent; " +
                          $"placed at {hearing.PlacedDb(declared):F1} dB against a step's {hearing.PlacedDb(Loudness.FootstepDb):F1} " +
                          $"(inside {Loudness.MinReferenceDistance} m no louder: the sleeve is about 0.4 m from the ear); octaves {DropsSpike.OctaveLine(pcm)}");
        return DropsSpike.Write(outDir, stem + ".wav", pcm, new List<(float, float, float)>());
    }
}
