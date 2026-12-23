using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Materials;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Box = OpenFPS.Acoustics.AcousticBox;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// A vehicle's body shell is in the acoustic scene (VehicleShells, docs/PHYSICS_BOUNDARY.md 18.15): it follows
/// the vehicle, it stands between a source and an ear, its own sources are out of it and not behind it, and an ear
/// in its cab hears the street through its glass. Traced in the direct scene of a TileSceneSet with vehicles,
/// opt-in as TileSceneSetTests (OPENFPS_STEAMAUDIO_TESTS).
/// </summary>
public class VehicleShellSceneTests
{
    private readonly ITestOutputHelper _o;
    public VehicleShellSceneTests(ITestOutputHelper o) => _o = o;

    private static readonly Quaternion Q = Quaternion.Identity;

    private static List<Box> Ground() => new()
    {
        new(new Vector3(0, -0.1f, 0), new Vector3(300, 0.2f, 300), Q, "Asphalt"),
    };

    private static OpenFPS.Sound.VehicleBodyShell Shell(string kind)
    {
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));
        return MachineRegistry.Shell(kind);
    }

    private static TileSceneSet.VehiclePose Pose(int id, string kind, Vector3 at, Quaternion? turn = null)
        => new(id, kind, Shell(kind), at, turn ?? Q);

    /// <summary>A tile set with vehicles over the ground, and a simulator tracing its direct scene.</summary>
    private sealed class Rig : IDisposable
    {
        public readonly IntPtr Context = SteamAudioForTests.EmbreeContext;
        public readonly TileSceneSet Set;
        public readonly SteamAudioSimulator Sim;
        public readonly IntPtr Source;

        public Rig(List<Box>? boxes = null)
        {
            AcousticRegistry.Initialize();
            Set = new TileSceneSet(Context, 20f, withVehicles: true);
            Sim = new SteamAudioSimulator(Context, maxSources: 8);
            Set.Update(boxes ?? Ground());
            Set.Assemble();
            Assert.NotNull(Set.Direct);
            Sim.SetScene(Set.Direct!);
            Source = Sim.AcquireSource();
        }

        public SteamAudioSimulator.DirectResult Trace(Vector3 ear, Vector3 source, float radius = 0.05f)
        {
            Sim.SetListener(ear);
            Sim.SetSourceInputs(Source, source, radius);
            Sim.Run();
            return Sim.GetResult(Source);
        }

        public void Dispose() { Sim.Dispose(); Set.Dispose(); }
    }

    private static float Db(float g) => 20f * MathF.Log10(MathF.Max(1e-5f, g));

    /// <summary>The level an ear takes of a source, dB: the line it sees plus what passes through what is in the way.</summary>
    private static float Level(SteamAudioSimulator.DirectResult r)
    {
        var p = SteamAudioSimulator.ToAcousticParams(r);
        return Db(p.EqMid);
    }

    [SteamAudioEmbreeFact]
    public void The_shell_follows_the_vehicle_and_stands_between_a_source_and_an_ear()
    {
        using var rig = new Rig();
        var ear = new Vector3(-9f, 1.0f, 0f);
        var source = new Vector3(9f, 1.0f, 0f);

        Assert.True(rig.Trace(ear, source).Visibility > 0.95f, "nothing is in the way before the vehicle is placed");

        rig.Set.SyncVehicles(new[] { Pose(7, "school_bus", Vector3.Zero) });
        var between = rig.Trace(ear, source);
        _o.WriteLine($"bus between: visibility {between.Visibility:F2}, mid transmission {Db(between.TransMid):F1} dB");
        Assert.True(between.Visibility < 0.1f, $"the bus between them is seen through ({between.Visibility:F2})");
        Assert.Equal(1, rig.Set.VehicleCount);

        // The transform takes effect: it drives away, and the line is clear; it comes back, and it is not.
        rig.Set.SyncVehicles(new[] { Pose(7, "school_bus", new Vector3(0, 0, 40f)) });
        Assert.True(rig.Trace(ear, source).Visibility > 0.95f, "the bus moved off the line and still blocks it");
        rig.Set.SyncVehicles(new[] { Pose(7, "school_bus", new Vector3(0.5f, 0, 0)) });
        Assert.True(rig.Trace(ear, source).Visibility < 0.1f, "the bus came back and does not block");

        // Turned a quarter turn, its length lies across the line: a bus end on is a 2.5 m wall, side on 12 m.
        var along = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        rig.Set.SyncVehicles(new[] { Pose(7, "school_bus", new Vector3(0, 0, 5f), along) });
        Assert.True(rig.Trace(ear, source).Visibility > 0.95f, "the turned bus blocks a line it is 5 m clear of, or the turn is ignored");

        // Gone from the list, it is gone from the scene.
        rig.Set.SyncVehicles(Array.Empty<TileSceneSet.VehiclePose>());
        Assert.True(rig.Trace(ear, source).Visibility > 0.95f, "a vehicle taken out still blocks");
        Assert.Equal(0, rig.Set.VehicleCount);
    }

    [SteamAudioEmbreeFact]
    public void A_vehicles_own_sources_are_not_behind_it_and_others_are()
    {
        using var rig = new Rig();
        var bus = Pose(3, "school_bus", Vector3.Zero);
        rig.Set.SyncVehicles(new[] { bus });
        var snap = new VehicleShells.Snapshot(new[] { bus });
        // Where the engine is, inside the body: from there the bus is round it whichever way the ear is.
        var engine = new Vector3(0.3f, 0.9f, 3.5f);
        foreach (var ear in new[] { new Vector3(12f, 1.0f, 3.5f), new Vector3(-12f, 1.0f, 3.5f), new Vector3(0.3f, 1.0f, 25f), new Vector3(0.3f, 1.0f, -25f), new Vector3(8f, 1.0f, 20f) })
        {
            Assert.True(VehicleShells.Outside(snap, 3, engine, ear, out var outside, out var local));
            var own = rig.Trace(ear, outside, 0.04f);
            var buried = rig.Trace(ear, engine, 0.04f);
            _o.WriteLine($"ear {ear}: source put at {outside}, visibility {own.Visibility:F2} ({Level(own):F1} dB); left at {engine} {buried.Visibility:F2} ({Level(buried):F1} dB)");
            Assert.True(own.Visibility > 0.95f, $"its own source is occluded by its own shell from {ear} ({own.Visibility:F2})");
            Assert.True(buried.Visibility < 0.5f || ear.X > 0, "the point left in the body is not behind its shell: this checks nothing");
        }
        // A source on the far side is behind it, and loses what the body takes off.
        var behind = rig.Trace(new Vector3(12f, 1.0f, 0f), new Vector3(-12f, 1.0f, 0f), 0.04f);
        _o.WriteLine($"another source across it: visibility {behind.Visibility:F2}, {Level(behind):F1} dB");
        Assert.True(behind.Visibility < 0.1f, $"a source behind the vehicle is not occluded ({behind.Visibility:F2})");
        Assert.True(Level(behind) < -3f, $"a source behind the vehicle is not attenuated ({Level(behind):F1} dB)");
    }

    /// <summary>A lorry's stack stands over its roof, outside its shell (Resonance's traffic report 1.12). Since the
    /// long-nosed tractor (a 2.85 m roof, the stack at 4 m behind the cab) nothing stands behind the stack, so the line
    /// crosses the body only from close in front, over the cab; from there and every other bearing it is carried out
    /// toward the ear, so the lorry is not heard through itself.</summary>
    [SteamAudioEmbreeFact]
    public void A_lorrys_stack_is_clear_of_its_own_body_from_every_bearing()
    {
        using var rig = new Rig();
        var lorry = Pose(3, "diesel_truck", Vector3.Zero);
        rig.Set.SyncVehicles(new[] { lorry });
        var snap = new VehicleShells.Snapshot(new[] { lorry });
        var stack = MachineRegistry.VehicleFor("diesel_truck").ExhaustOffset;
        int blockedLeft = 0, tried = 0, inside = 0;
        float worst = 1f;
        foreach (float radius in new[] { 4f, 6f, 12f, 20f })
            for (int deg = 0; deg < 360; deg += 5)
            {
                float a = deg * MathF.PI / 180f;
                var ear = new Vector3(MathF.Sin(a) * radius, 1.6f, MathF.Cos(a) * radius);
                // An ear in the body (the nose ahead, the frame behind at 4 m) has no outside way to the stack.
                if (Shell("diesel_truck").Shell.Contains(Vector3.Transform(ear, Quaternion.Inverse(lorry.Rotation)))) { inside++; continue; }
                Assert.True(VehicleShells.Outside(snap, 3, stack, ear, out var outside, out _));
                float own = rig.Trace(ear, outside, 0.04f).Visibility;
                float left = rig.Trace(ear, stack, 0.04f).Visibility;
                worst = MathF.Min(worst, own);
                tried++;
                if (left < 0.5f) blockedLeft++;
                if (own < 0.95f) _o.WriteLine($"{radius} m, {deg} degrees: put at {outside}, visibility {own:F2} (left where it was {left:F2})");
            }
        _o.WriteLine($"stack at {stack}; worst visibility {worst:F2}; left where it was, blocked from {blockedLeft} of {tried} ears ({inside} in the body)");
        Assert.True(blockedLeft > 0, "the stack left where it is is never behind the body: this checks nothing");
        Assert.True(worst > 0.95f, $"the stack is occluded by its own body from some ear ({worst:F2})");
    }

    /// <summary>
    /// A pickup's tailpipe sits past the back of its shell. Left where it was, the line from it to an ear ahead of the
    /// pickup grazed the bed or missed it as the pickup moved: Sean's powerstroke73 at 49 and 43 m went -27.9, -45.3,
    /// -27.7 dB inside 0.3 s as its blocking went 0.17, 0.89, 0.17 (Resonance's traffic report 1.3 and 1.11). Carried
    /// out along the line to the ear, it is clear from every bearing, 45 m off at ear height, the one where the line
    /// only grazes the back corner among them.
    /// </summary>
    [SteamAudioEmbreeFact]
    public void A_pickups_tailpipe_is_clear_of_its_own_body_from_every_bearing()
    {
        using var rig = new Rig();
        var pickup = Pose(4, "powerstroke73", Vector3.Zero);
        rig.Set.SyncVehicles(new[] { pickup });
        var snap = new VehicleShells.Snapshot(new[] { pickup });
        var pipe = MachineRegistry.Shell("powerstroke73").Sources.First(s => s.Part == MachineModels.Exhaust).At;
        int blockedLeft = 0;
        float worst = 1f;
        for (int deg = 0; deg < 360; deg += 2)
        {
            float a = deg * MathF.PI / 180f;
            var ear = new Vector3(MathF.Sin(a) * 45f, 1.52f, MathF.Cos(a) * 45f);
            Assert.True(VehicleShells.Outside(snap, 4, pipe, ear, out var outside, out _));
            float own = rig.Trace(ear, outside, 0.04f).Visibility;
            float left = rig.Trace(ear, pipe, 0.04f).Visibility;
            worst = MathF.Min(worst, own);
            if (left < 0.5f) blockedLeft++;
            if (own < 0.95f) _o.WriteLine($"{deg} degrees: put at {outside}, visibility {own:F2} (left where it was {left:F2})");
        }
        _o.WriteLine($"worst visibility {worst:F2}; left where it was, blocked from {blockedLeft} of 180 bearings");
        Assert.True(blockedLeft > 0, "the pipe left where it is is never behind the body: this checks nothing");
        Assert.True(worst > 0.95f, $"the tailpipe is occluded by its own body from some bearing ({worst:F2})");
    }

    [SteamAudioEmbreeFact]
    public void An_ear_in_the_cab_hears_the_street_through_glass_and_panels()
    {
        using var rig = new Rig();
        rig.Set.SyncVehicles(new[] { Pose(5, "school_bus", Vector3.Zero) });
        var street = new Vector3(10f, 1.4f, 0f);
        var outside = new Vector3(20f, 1.4f, 0f);

        var heard = rig.Trace(new Vector3(0f, 1.4f, 0f), street, 0.1f);
        var open = rig.Trace(outside, street, 0.1f);
        _o.WriteLine($"cab: visibility {heard.Visibility:F2}, low {Db(heard.TransLow):F1} mid {Db(heard.TransMid):F1} high {Db(heard.TransHigh):F1} dB"
                   + $"; out in the open {Level(open):F1} dB");
        Assert.True(open.Visibility > 0.95f);
        Assert.True(heard.Visibility < 0.5f, $"the street is heard in the cab with nothing in the way ({heard.Visibility:F2})");
        Assert.True(Db(heard.TransHigh) < Db(heard.TransLow), "the glass and the panels take the top off more than the bottom");
        Assert.True(Db(heard.TransMid) > -80f, "the cab is sealed: the street is not heard at all");
    }

    /// <summary>What the shell takes off the street at a seat, against what the cabin model (CarWindow.CabinLossDb, which
    /// the cab's enclosure applies with the lever off) says it takes, per kind: printed for the survey (18.15).</summary>
    [SteamAudioEmbreeFact]
    public void The_cabs_shell_against_the_cabin_model()
    {
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));
        foreach (var kind in new[] { "school_bus", "boxer4", "diesel_truck", "step_van", "v10" })
        {
            using var rig = new Rig();
            var shell = Shell(kind);
            var profile = MachineRegistry.VehicleFor(kind);
            var model = CabinWalls.LossDb(profile, 0f, 0f);
            rig.Set.SyncVehicles(new[] { Pose(1, kind, Vector3.Zero) });
            // A seat: a cab's middle, at ear height over the floor.
            float y = shell.Shell.Spec.Underside + 1.0f;
            float z = shell.Shell.Spec.Sections.Where(c => c.Cabin).Select(c => 0.5f * (c.FromZ + c.ToZ)).DefaultIfEmpty(0f).First();
            var seat = new Vector3(0f, y, z);
            string row = $"{kind,-13} {shell.Shell.Mesh.TriangleCount,4} triangles; seat {seat}";
            foreach (var (name, street) in new[] { ("beside", new Vector3(12f, y, z)), ("ahead", new Vector3(0f, y, z + 20f)) })
            {
                var r = rig.Trace(seat, street, 0.1f);
                row += $"; {name}: low {Db(r.TransLow):F1} mid {Db(r.TransMid):F1} high {Db(r.TransHigh):F1} dB (vis {r.Visibility:F2})";
            }
            var across = rig.Trace(new Vector3(12f, y, z), new Vector3(-12f, y, z), 0.1f);
            row += $"; across: low {Db(across.TransLow):F1} mid {Db(across.TransMid):F1} high {Db(across.TransHigh):F1} dB";
            _o.WriteLine(row + $"; model low {model.Low:F1} mid {model.Mid:F1} high {model.High:F1} dB");
        }
    }

    [SteamAudioEmbreeFact]
    public void Forty_vehicles_move_and_commit_within_the_frame_budget()
    {
        using var rig = new Rig();
        var kinds = new[] { "school_bus", "diesel_truck", "boxer4", "step_van" };
        var poses = new TileSceneSet.VehiclePose[40];
        var worst = 0.0;
        double total = 0;
        int steps = 60;
        for (int step = 0; step < steps; step++)
        {
            for (int i = 0; i < poses.Length; i++)
                poses[i] = Pose(100 + i, kinds[i % kinds.Length], new Vector3(-90f + 5f * i + step * 0.4f, 0f, (i % 5) * 8f - 16f),
                                Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.01f * step));
            rig.Set.SyncVehicles(poses);
            if (step == 0) continue;   // the first makes the instances
            worst = Math.Max(worst, rig.Set.LastSyncMs);
            total += rig.Set.LastSyncMs;
            Assert.Equal(40, rig.Set.LastMoved);
        }
        _o.WriteLine($"40 vehicles moved and committed: mean {total / (steps - 1):F2} ms, worst {worst:F2} ms");
        Assert.Equal(40, rig.Set.VehicleCount);
        Assert.True(worst < 8.0, $"{worst:F2} ms to move and commit 40 vehicles");
    }

    /// <summary>
    /// A build (a door swung, the pair made afresh) runs beside the worker moving the bodies in the pair it traces, as
    /// in the game: making the fresh pair's instances commits every tile's sub-scene, which the traced pair shares,
    /// and the bodies' commit reads them. Before 12-09 the two ran unguarded and the client died in libphonon.
    /// </summary>
    private const int TractorId = 50, TrailerId = 60;

    /// <summary>The trailer, alone or behind the long-nosed tractor, as VehicleShells.Of hands bodies to the scene.</summary>
    private static VehicleShells.Snapshot TrailerSnapshot(Vector3 ear, bool withTractor)
    {
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));
        var w = new ClientWorldState();
        w.Clear(new Vector3(400, 100, 400));
        float coupling = TrailerGeometry.TractorKingpinZ - TrailerGeometry.BodyCentreBehindKingpinMetres;
        if (withTractor)
        {
            var v = MachineRegistry.VehicleFor("diesel_truck");
            w.RegisterDefinition(new EntityDefinition
            {
                EntityId = TractorId, Type = EntityType.NPC, Moves = true,
                Transform = new Transform { Position = Vector3.Zero, Rotation = Q, Scale = Vector3.One },
                Collider = new ColliderComponent
                {
                    Shape = ColliderShape.Box,
                    Size = new Vector3(v.WidthMetres, v.HeightMetres, v.LengthMetres), IsSolid = true,
                },
                Material = new MaterialComponent { Material = "Metal" },
                SoundEmitter = new SoundEmitterComponent
                {
                    SoundId = "engine:diesel_truck", IsSynth = true, Mode = PlaybackMode.LoopOne,
                },
            });
        }
        w.RegisterDefinition(new EntityDefinition
        {
            EntityId = TrailerId, Type = EntityType.NPC, Moves = true,
            Transform = new Transform
            {
                Position = new Vector3(0f, 0f, withTractor ? coupling : 0f), Rotation = Q, Scale = Vector3.One,
            },
            Collider = new ColliderComponent
            {
                Shape = ColliderShape.Box,
                Size = new Vector3(TrailerGeometry.BodyWidthMetres, TrailerGeometry.BodyHeightMetres,
                                   TrailerGeometry.BodyLengthMetres),
                IsSolid = true,
            },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent
            {
                SoundId = "trailer:dry_van_48", IsSynth = true, Mode = PlaybackMode.LoopOne,
            },
            Trailer = new TrailerComponent { Preset = "dry_van_48", TowedById = withTractor ? TractorId : -1 },
        });
        return VehicleShells.Of(w.GetSnapshot(), ear);
    }

    /// <summary>
    /// The trailer's shell is in the same scene path as the cars' (VehicleShells -> TileSceneSet.SyncVehicles):
    /// it follows the trailer, blocks a source behind it by its stage-5 crossing law, and its own drum point
    /// comes out of the box by the shortest way.
    /// </summary>
    [SteamAudioEmbreeFact]
    public void A_trailers_shell_is_in_the_scene_and_blocks_a_source_behind_it()
    {
        using var rig = new Rig();
        var ear = new Vector3(0f, 1.6f, 12f);
        var source = new Vector3(0f, 1.0f, -12f);
        var snap = TrailerSnapshot(ear, withTractor: false);
        Assert.Equal(1, snap.Count);
        Assert.True(snap.TryKind(TrailerId, out string kind));
        Assert.Equal("dry_van_48", kind);
        rig.Set.SyncVehicles(snap.Poses);
        Assert.Equal(1, rig.Set.VehicleCount);

        var behind = rig.Trace(ear, source, 0.04f);
        var loss = VehicleShells.TrailerCrossingLossDb("dry_van_48");
        float wantLow = MathF.Pow(10f, 1.5f * loss.Low / 20f);
        float wantMid = MathF.Pow(10f, 1.5f * loss.Mid / 20f);
        float wantHigh = MathF.Pow(10f, 1.5f * loss.High / 20f);
        _o.WriteLine($"trailer between: visibility {behind.Visibility:F2}, trans {Db(behind.TransLow):F1}/{Db(behind.TransMid):F1}/{Db(behind.TransHigh):F1} dB "
                   + $"(want {Db(wantLow):F1}/{Db(wantMid):F1}/{Db(wantHigh):F1})");
        Assert.True(behind.Visibility < 0.1f, $"the trailer between them is seen through ({behind.Visibility:F2})");
        Assert.Equal(wantLow, behind.TransLow, 2);
        Assert.Equal(wantMid, behind.TransMid, 2);
        Assert.Equal(wantHigh, behind.TransHigh, 2);

        // Its own sound comes out of the closed box toward the ear and is not occluded by its own shell.
        var drum = VehicleBodyShell.TrailerDrumPoint;
        Assert.True(VehicleShells.Outside(snap, TrailerId, drum, ear, out var outside, out _));
        Assert.True(outside.Z > drum.Z, $"the drum point {drum} was carried to {outside}, not toward the ear");
        var own = rig.Trace(ear, outside, 0.04f);
        Assert.True(own.Visibility > 0.95f, $"the trailer's own drum point is occluded by its shell ({own.Visibility:F2})");

        // The transform takes effect: moved off the line it is clear, moved back it blocks again.
        var moved = new List<TileSceneSet.VehiclePose>(snap.Poses);
        moved[0] = new TileSceneSet.VehiclePose(TrailerId, "dry_van_48",
            VehicleShells.TrailerShell("dry_van_48"), new Vector3(0f, 0f, 40f), Q);
        rig.Set.SyncVehicles(moved);
        Assert.True(rig.Trace(ear, source, 0.04f).Visibility > 0.95f, "the trailer moved off the line and still blocks it");
        rig.Set.SyncVehicles(snap.Poses);
        Assert.True(rig.Trace(ear, source, 0.04f).Visibility < 0.1f, "the trailer came back and does not block it");
    }

    /// <summary>
    /// The tractor's stack behind the trailer is heard round the trailer, not through its own body: the own-body
    /// carry of the tractor does not pass the trailer, the line through the trailer is blocked, and a listener
    /// off to the side past its end hears it clear.
    /// </summary>
    [SteamAudioEmbreeFact]
    public void The_stack_through_the_trailer_is_blocked_and_round_its_end_is_clear()
    {
        using var rig = new Rig();
        var ear = new Vector3(0f, 1.6f, -20f);
        var snap = TrailerSnapshot(ear, withTractor: true);
        Assert.Equal(2, snap.Count);
        rig.Set.SyncVehicles(snap.Poses);
        Assert.Equal(2, rig.Set.VehicleCount);
        var stack = MachineRegistry.VehicleFor("diesel_truck").ExhaustOffset;
        Assert.True(VehicleShells.Outside(snap, TractorId, stack, ear, out var outside, out _));
        Assert.Equal(stack, outside);

        var blocked = rig.Trace(ear, outside, 0.04f);
        _o.WriteLine($"stack {stack} heard at {ear}: visibility {blocked.Visibility:F2}, trans "
                   + $"{Db(blocked.TransLow):F1}/{Db(blocked.TransMid):F1}/{Db(blocked.TransHigh):F1} dB");
        Assert.True(blocked.Visibility < 0.1f, $"the stack is not occluded by the trailer ({blocked.Visibility:F2})");
        Assert.True(Level(blocked) < -3f, $"the stack behind the trailer is not attenuated ({Level(blocked):F1} dB)");

        var clearEar = new Vector3(25f, 1.6f, -20f);
        var round = rig.Trace(clearEar, outside, 0.04f);
        Assert.True(round.Visibility > 0.95f, $"the stack round the trailer's end is blocked ({round.Visibility:F2})");
    }

    [SteamAudioEmbreeFact]
    public void Bodies_move_while_a_build_makes_a_pair_afresh()
    {
        AcousticRegistry.Initialize();
        var ctx = SteamAudioForTests.EmbreeContext;
        using var set = new TileSceneSet(ctx, 20f, withVehicles: true) { Lab = new() { TileRecycleShare = 0 } };
        using var sim = new SteamAudioSimulator(ctx, maxSources: 8);
        List<Box> World(int swing)
        {
            var boxes = Ground();
            for (int x = -4; x <= 4; x++)
                for (int z = -4; z <= 4; z++)
                    boxes.Add(new(new Vector3(x * 20f + 3f, 1.5f, z * 20f + 3f), new Vector3(4f, 3f, 0.2f), Q, "Brick"));
            boxes.Add(new(new Vector3(1f, 1f, 1f), new Vector3(0.9f, 2f, 0.04f),
                          Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.2f * (swing % 8)), "Wood"));
            return boxes;
        }
        set.Update(World(0));
        set.Assemble();
        var traced = set.Direct!;
        sim.SetScene(traced);

        var kinds = new[] { "school_bus", "diesel_truck", "boxer4", "step_van" };
        var poses = new TileSceneSet.VehiclePose[12];
        int syncs = 0, builds = 0;
        var until = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < until)
        {
            int swing = ++builds;
            var build = Task.Run(() => { set.Update(World(swing)); set.Assemble(); });
            while (!build.IsCompleted)
            {
                for (int i = 0; i < poses.Length; i++)
                    poses[i] = Pose(200 + i, kinds[i % kinds.Length], new Vector3(-60f + 10f * i + syncs * 0.1f % 20f, 0f, (i % 3) * 8f - 8f));
                set.SyncVehicles(poses, traced);
                syncs++;
            }
            build.GetAwaiter().GetResult();
            traced = set.Direct!;
            sim.SetScene(traced);
        }
        _o.WriteLine($"{builds} builds, {syncs} syncs beside them, {set.SyncsSkipped} left while a build held the scenes, {set.Recycles} pairs made afresh");
        Assert.True(set.Recycles > 0);
        Assert.True(set.SyncsSkipped > 0, "no sync met a build");
        set.SyncVehicles(poses, traced);
        Assert.Equal(poses.Length, set.VehicleCount);
    }
}
