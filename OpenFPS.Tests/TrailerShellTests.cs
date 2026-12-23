using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The trailer as a barrier and a body in the acoustic scene (docs/TRAILER.md section 6 stage 7): its
/// stage-5 shell recipe's crossing law, its box from TrailerGeometry with the 1.0668 m open underside,
/// the same Maekawa shadow as vehicles, and the stack heard round the trailer rather than through its own body.
/// </summary>
public class TrailerShellTests
{
    private readonly ITestOutputHelper _o;
    public TrailerShellTests(ITestOutputHelper o) => _o = o;

    private const string SoundId = "trailer:dry_van_48";
    private const string Preset = "dry_van_48";
    private const int TractorId = 50, TrailerId = 60, SourceId = 99;

    private static readonly Vector3 TrailerSize = new(TrailerGeometry.BodyWidthMetres, TrailerGeometry.BodyHeightMetres,
                                                       TrailerGeometry.BodyLengthMetres);
    private static readonly Quaternion Straight = Quaternion.Identity;

    private static ClientWorldState World()
    {
        var w = new ClientWorldState();
        w.Clear(new Vector3(400, 100, 400));
        return w;
    }

    private static void AddBody(ClientWorldState w, int id, Vector3 restsAt, Vector3 size, string soundId,
                                float yaw = 0f, TrailerComponent? trailer = null)
    {
        w.RegisterDefinition(new EntityDefinition
        {
            EntityId = id, Type = EntityType.NPC, Moves = true,
            Transform = new Transform
            {
                Position = restsAt, Rotation = Quaternion.CreateFromYawPitchRoll(yaw, 0f, 0f), Scale = Vector3.One,
            },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = size, IsSolid = true },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = soundId, IsSynth = true, Mode = PlaybackMode.LoopOne },
            Trailer = trailer ?? default,
        });
    }

    private static void AddTrailer(ClientWorldState w, int id = TrailerId, Vector3? at = null, float yaw = 0f, int tractor = -1)
        => AddBody(w, id, at ?? Vector3.Zero, TrailerSize, SoundId, yaw, new TrailerComponent { Preset = Preset, TowedById = tractor });

    private static void AddTractor(ClientWorldState w, Vector3 at, float yaw = 0f)
    {
        var profile = MachineRegistry.VehicleFor("diesel_truck");
        AddBody(w, TractorId, at, new Vector3(profile.WidthMetres, profile.HeightMetres, profile.LengthMetres),
                "engine:diesel_truck", yaw);
    }

    private static AcousticPathData Clear(Vector3 source, float distance = 20f)
        => new(0f, source, distance, eqL: 1f, eqM: 1f, eqH: 1f);

    private static float DbToGain(float db) => MathF.Pow(10f, db / 20f);

    private static float LossDbAt(float detour, float hz) => VehicleShadow.Loss(detour, hz);

    /// <summary>The trailer's crossing law is the stage-5 shell recipe's own panels: thin aluminium sides,
    /// ends and roof, and the oak floor, combined by area; the least transparent band is the highest.</summary>
    [Fact]
    public void TheTrailersCrossingLawComesFromItsShellRecipe()
    {
        var gains = VehicleShells.TrailerCrossingGains(Preset);
        var loss = VehicleShells.TrailerCrossingLossDb(Preset);
        _o.WriteLine($"trailer crossing gains {gains.Low:F4}/{gains.Mid:F4}/{gains.High:F4}; "
                   + $"loss {loss.Low:F2}/{loss.Mid:F2}/{loss.High:F2} dB");
        Assert.True(gains.Low > gains.Mid && gains.Mid > gains.High && gains.High > 0f, $"{gains}: not thin-sheet transmission");
        Assert.True(loss.Low < 0f && loss.Mid < loss.Low && loss.High < loss.Mid, $"{loss}");
        Assert.Equal(20f * MathF.Log10(gains.Low), loss.Low, 4);
        Assert.Equal(20f * MathF.Log10(gains.Mid), loss.Mid, 4);
        Assert.Equal(20f * MathF.Log10(gains.High), loss.High, 4);

        // Independent of the cached helper: the shell's material names and the recipe's own sheet and floor
        // thicknesses, energy-averaged over the box's faces, agree with the helper.
        var shell = VehicleShells.TrailerShell(Preset);
        var spec = shell.Shell.Spec;
        var sec = spec.Sections[0];
        float length = sec.ToZ - sec.FromZ, width = spec.Width, height = sec.Top - spec.Underside;
        var panel = OpenFPS.Materials.AcousticRegistry.GetProperties(shell.MaterialOf(BodyFace.Panel));
        var floor = OpenFPS.Materials.AcousticRegistry.GetProperties(shell.MaterialOf(BodyFace.Floor));
        Assert.Equal("Aluminium", shell.MaterialOf(BodyFace.Panel));
        Assert.Equal("Wood", shell.MaterialOf(BodyFace.Floor));
        double low = 0, mid = 0, high = 0, area = 0;
        void Add(double a, OpenFPS.Materials.MaterialProperties p, float t, float fa, float fb)
        {
            var g = OpenFPS.Acoustics.WallTransmission.PanelBandGains(p, t, fa, fb, WallBuild.Solid);
            area += a; low += a * g.Low * g.Low; mid += a * g.Mid * g.Mid; high += a * g.High * g.High;
        }
        Add(2 * height * length, panel, TrailerBodySpec.AluminiumSheetThicknessMetres, height, length);
        Add(2 * height * width, panel, TrailerBodySpec.AluminiumSheetThicknessMetres, height, width);
        Add(width * length, panel, TrailerBodySpec.AluminiumSheetThicknessMetres, width, length);
        Add(width * length, floor, TrailerBodySpec.FloorThicknessMetres, width, length);
        Assert.Equal(MathF.Sqrt((float)(low / area)), gains.Low, 4);
        Assert.Equal(MathF.Sqrt((float)(mid / area)), gains.Mid, 4);
        Assert.Equal(MathF.Sqrt((float)(high / area)), gains.High, 4);
    }

    /// <summary>A trailer body is in VehicleShells.Of with its own shell, the closed box from TrailerGeometry.</summary>
    [Fact]
    public void ATrailerIsABodyInTheShellSnapshot()
    {
        var w = World();
        AddTrailer(w, TrailerId, new Vector3(2f, 0f, -3f), 0.4f, TractorId);
        var snap = VehicleShells.Of(w.GetSnapshot(), new Vector3(0f, 1.6f, 0f));
        Assert.Equal(1, snap.Count);
        Assert.True(snap.TryGet(TrailerId, out var at, out var rotation));
        Assert.Equal(new Vector3(2f, 0f, -3f), at);
        Assert.Equal(Quaternion.CreateFromYawPitchRoll(0.4f, 0f, 0f), rotation);
        Assert.True(snap.TryKind(TrailerId, out string kind));
        Assert.Equal(Preset, kind);
        Assert.True(snap.TryBody(TrailerId, out var body));
        Assert.Equal(VehicleShells.TrailerShell(Preset).Shell.Mesh.Hash, body.Shell.Mesh.Hash);
        Assert.Equal(TrailerSize.X, body.Shell.Spec.Width, 4);
        Assert.Equal(TrailerGeometry.UndersideMetres, body.Shell.Spec.Underside, 4);
        Assert.Equal(TrailerGeometry.BodyHeightMetres, body.Shell.Spec.Sections[0].Top, 4);
        Assert.Equal(TrailerGeometry.BodyLengthMetres, body.Shell.Spec.Sections[0].ToZ - body.Shell.Spec.Sections[0].FromZ, 4);
    }

    /// <summary>
    /// A source behind the trailer and an ear ahead of it cross the box: Maekawa's law per band takes
    /// its detour off the path, with the top band the worst, and the detour is the same whichever way
    /// the sound crosses.
    /// </summary>
    [Fact]
    public void ASourceBehindTheTrailerIsShadedByTheMaekawaAmountPerBand()
    {
        var w = World();
        AddTrailer(w);
        var source = new Vector3(0f, 1.0f, -12f);
        var ear = new Vector3(0f, 1.6f, 12f);
        float detour = VehicleShadow.Detour(Vector3.Zero, Straight, TrailerSize, ear, source,
                                            TrailerGeometry.UndersideMetres);
        float low = LossDbAt(detour, 150f), mid = LossDbAt(detour, 1000f), high = LossDbAt(detour, 4000f);
        _o.WriteLine($"behind the trailer: detour {detour:F3} m, Maekawa low {low:F2}, mid {mid:F2}, high {high:F2} dB");
        Assert.True(detour > 0.2f, $"the box does not intercept the line: detour {detour}");
        Assert.True(high > mid && mid > low && low > 0f, $"{low}/{mid}/{high} dB");
        Assert.Equal(low, LossDbAt(detour, 150f), 4);

        var path = Clear(source, 24f);
        float worst = VehicleShadow.Apply(ref path, w.GetSnapshot(), SourceId, source, ear, -1);
        Assert.Equal(high, worst, 4);
        Assert.Equal(DbToGain(-low), path.EqLow, 4);
        Assert.Equal(DbToGain(-mid), path.EqMid, 4);
        Assert.Equal(DbToGain(-high), path.EqHigh, 4);
        Assert.True(path.EqLow > path.EqMid && path.EqMid > path.EqHigh && path.EqHigh < 1f,
            $"bands {path.EqLow:F3}/{path.EqMid:F3}/{path.EqHigh:F3}");
    }

    /// <summary>
    /// The box's underside is 1.0668 m of open air: a road-level line passes under it with no shadow,
    /// where the car's fixed 0.2 m underside law would have stopped it.
    /// </summary>
    [Fact]
    public void TheGapUnderTheBoxLetsARoadLevelPathThrough()
    {
        var w = World();
        AddTrailer(w);
        var source = new Vector3(0f, 0.4f, -12f);
        var ear = new Vector3(0f, 0.4f, 12f);
        Assert.Equal(0f, VehicleShadow.Detour(Vector3.Zero, Straight, TrailerSize, ear, source,
                                               TrailerGeometry.UndersideMetres));
        Assert.True(VehicleShadow.Detour(Vector3.Zero, Straight, TrailerSize, ear, source) > 0f,
            "with a car's 0.2 m underside the same line is not blocked: this checks nothing");

        var path = Clear(source, 24f);
        Assert.Equal(0f, VehicleShadow.Apply(ref path, w.GetSnapshot(), SourceId, source, ear, -1));
        Assert.Equal(1f, path.EqLow);
        Assert.Equal(1f, path.EqMid);
        Assert.Equal(1f, path.EqHigh);
    }

    /// <summary>A trailer in the scene lets what went through its shell out round the box by its own law.</summary>
    [Fact]
    public void ATrailerInTheSceneLeaksThroughItsShellRecipe()
    {
        var w = World();
        AddTrailer(w);
        var source = new Vector3(0f, 1.0f, -12f);
        var ear = new Vector3(0f, 1.6f, 12f);
        var snap = VehicleShells.Of(w.GetSnapshot(), ear);
        Assert.Equal(1, snap.Count);

        var loss = VehicleShells.TrailerCrossingLossDb(Preset);
        float throughLow = DbToGain(1.5f * loss.Low);
        float throughMid = DbToGain(1.5f * loss.Mid);
        float throughHigh = DbToGain(1.5f * loss.High);
        float detour = VehicleShadow.Detour(Vector3.Zero, Straight, TrailerSize, ear, source, TrailerGeometry.UndersideMetres);
        float roundLow = DbToGain(-LossDbAt(detour, 150f));
        float roundMid = DbToGain(-LossDbAt(detour, 1000f));
        float roundHigh = DbToGain(-LossDbAt(detour, 4000f));

        var path = new AcousticPathData(0f, source, 24f, eqL: throughLow, eqM: throughMid, eqH: throughHigh)
        {
            ThroughLow = throughLow, ThroughMid = throughMid, ThroughHigh = throughHigh,
        };
        VehicleShadow.Apply(ref path, w.GetSnapshot(), SourceId, source, ear, -1, snap);
        _o.WriteLine($"trailer shell through {throughLow:F4}/{throughMid:F4}/{throughHigh:F4}; "
                   + $"leak eq {path.EqLow:F4}/{path.EqMid:F4}/{path.EqHigh:F4}");
        Assert.Equal(MathF.Min(1f, MathF.Sqrt(throughLow * throughLow + roundLow * roundLow)), path.EqLow, 4);
        Assert.Equal(MathF.Min(1f, MathF.Sqrt(throughMid * throughMid + roundMid * roundMid)), path.EqMid, 4);
        Assert.Equal(MathF.Min(1f, MathF.Sqrt(throughHigh * throughHigh + roundHigh * roundHigh)), path.EqHigh, 4);
        Assert.True(path.EqLow > throughLow && path.EqMid > throughMid && path.EqHigh > throughHigh,
            "nothing went round the trailer");

        // The barrier alone is the Maekawa loss over the same line.
        var alone = Clear(source, 24f);
        VehicleShadow.Apply(ref alone, w.GetSnapshot(), SourceId, source, ear, -1);
        Assert.Equal(roundLow, alone.EqLow, 4);
        Assert.Equal(roundMid, alone.EqMid, 4);
        Assert.Equal(roundHigh, alone.EqHigh, 4);
    }

    /// <summary>
    /// The tractor's stack is heard round the trailer because the trailer is another moving body, not the
    /// stack's own: no own-body bypass carries the stack past the trailer, the line through the trailer is
    /// shaded, and a line that clears its end is clear.
    /// </summary>
    [Fact]
    public void AStackThroughTheTrailerIsBlockedAndItsOwnBodyDoesNotPassIt()
    {
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));
        var w = World();
        AddTractor(w, Vector3.Zero);
        float coupling = TrailerGeometry.TractorKingpinZ - TrailerGeometry.BodyCentreBehindKingpinMetres;
        AddTrailer(w, TrailerId, new Vector3(0f, 0f, coupling), 0f, TractorId);
        var stack = MachineRegistry.VehicleFor("diesel_truck").ExhaustOffset;
        var ear = new Vector3(0f, 1.6f, -20f);
        var snap = VehicleShells.Of(w.GetSnapshot(), ear);
        Assert.Equal(2, snap.Count);
        Assert.True(snap.TryKind(TractorId, out string tractorKind));
        Assert.Equal("diesel_truck", tractorKind);
        Assert.True(snap.TryKind(TrailerId, out string trailerKind));
        Assert.Equal(Preset, trailerKind);

        // The tractor's own shell leaves a stack point above its roof where it is: the trailer is a different
        // body, so the own-body carry does not reach past it.
        Assert.True(VehicleShells.Outside(snap, TractorId, stack, ear, out var outside, out _));
        Assert.Equal(stack, outside);
        Assert.False(VehicleShells.TrailerShell(Preset).Shell.Contains(stack - new Vector3(0f, 0f, coupling)));

        float trailerDetour = VehicleShadow.Detour(new Vector3(0f, 0f, coupling), Straight, TrailerSize, ear, stack,
                                                   TrailerGeometry.UndersideMetres);
        float low = LossDbAt(trailerDetour, 150f), mid = LossDbAt(trailerDetour, 1000f), high = LossDbAt(trailerDetour, 4000f);
        _o.WriteLine($"stack {stack} heard at {ear}: trailer detour {trailerDetour:F3} m, "
                   + $"Maekawa {low:F2}/{mid:F2}/{high:F2} dB");
        Assert.True(trailerDetour > 0.2f, $"the stack line missed the trailer: detour {trailerDetour}");
        var through = Clear(stack, Vector3.Distance(stack, ear));
        float worst = VehicleShadow.Apply(ref through, w.GetSnapshot(), TractorId, stack, ear, -1);
        Assert.Equal(high, worst, 4);
        Assert.True(through.EqHigh < DbToGain(-low), $"the stack behind the trailer was not shaded ({through.EqHigh:F3})");

        // A listener far to the side and behind hears the stack round the trailer's front end: the line clears it.
        var clearEar = new Vector3(25f, 1.6f, -20f);
        Assert.Equal(0f, VehicleShadow.Detour(new Vector3(0f, 0f, coupling), Straight, TrailerSize, clearEar, stack,
                                              TrailerGeometry.UndersideMetres));
        var round = Clear(stack, Vector3.Distance(stack, clearEar));
        Assert.Equal(0f, VehicleShadow.Apply(ref round, w.GetSnapshot(), TractorId, stack, clearEar, -1));
        Assert.Equal(1f, round.EqHigh);
    }

    /// <summary>A bobtail tractor with no trailer is the vehicle it was: one shell, no trailer, no shadow
    /// from behind on the stack's own line.</summary>
    [Fact]
    public void ABobtailIsUnchanged()
    {
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));
        var w = World();
        AddTractor(w, Vector3.Zero);
        var snap = VehicleShells.Of(w.GetSnapshot(), new Vector3(0f, 1.6f, -20f));
        Assert.Equal(1, snap.Count);
        Assert.True(snap.TryKind(TractorId, out string kind));
        Assert.Equal("diesel_truck", kind);
        Assert.True(snap.TryBody(TractorId, out var body));
        Assert.Equal(MachineRegistry.Shell("diesel_truck").Shell.Mesh.Hash, body.Shell.Mesh.Hash);

        var stack = MachineRegistry.VehicleFor("diesel_truck").ExhaustOffset;
        var ear = new Vector3(0f, 1.6f, -20f);
        var path = Clear(stack, Vector3.Distance(stack, ear));
        Assert.Equal(0f, VehicleShadow.Apply(ref path, w.GetSnapshot(), TractorId, stack, ear, -1));
        Assert.Equal(1f, path.EqLow);
        Assert.Equal(1f, path.EqMid);
        Assert.Equal(1f, path.EqHigh);
    }
}
