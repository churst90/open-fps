using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Audio.SteamAudio;
using OpenFPS.Client.Core;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Models;
using OpenFPS.Geometry;

namespace OpenFPS.Tests;

/// <summary>
/// A sound a host plays under an id of its own can name the vehicle body it belongs to (AudioSource.Body): the
/// library then treats it as the body's own wherever it decides that (the Maekawa shadow, the point put outside the
/// shell, the request the worker places from its own pose snapshot). A sound naming no body, and an open-fps vehicle
/// whose emitter is its own body, decide as they always have.
/// </summary>
public class VehicleBodyIdTests
{
    private static readonly Vector3 Ear = new(0f, 1.6f, 0f);
    private static readonly Vector3 Source = new(0f, 0.6f, 20f);
    private static readonly Vector3 BusSize = new(2.5f, 3.2f, 12f);
    private const int BusId = 60, VoiceId = 5000;

    private static ClientWorldState WorldWithBus(float alongMetres)
    {
        var w = new ClientWorldState();
        w.Clear(new Vector3(400, 100, 400));
        // A bus across the line to the sound, then shifted along it as a body found ahead of its voices would be.
        w.RegisterDefinition(new EntityDefinition
        {
            EntityId = BusId, Type = EntityType.NPC, Moves = true,
            Transform = new Transform { Position = new Vector3(0f, 0f, 10f + alongMetres), Rotation = Quaternion.CreateFromYawPitchRoll(MathF.PI / 2f, 0f, 0f), Scale = Vector3.One },
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = BusSize, IsSolid = true },
            Material = new MaterialComponent { Material = "Metal" },
        });
        return w;
    }

    private static AcousticPathData Clear() => new(0f, Source, 20f, eqL: 1f, eqM: 1f, eqH: 1f);

    private static AudioSource Voice(int? body)
    {
        var s = new AudioSource(VoiceId);
        s.Set(new SourceSpec(), new SourceState { Position = Source }, body: body);
        return s;
    }

    [Fact]
    public void ASourceNamesItselfUnlessToldOtherwise()
    {
        var s = new AudioSource(7);
        Assert.Equal(7, s.BodyId);
        s.Set(new SourceSpec(), new SourceState(), body: 3);
        Assert.Equal(3, s.BodyId);
        s.Set(new SourceSpec(), new SourceState());
        Assert.Equal(7, s.BodyId);
    }

    [Theory]
    [InlineData(-1f)]
    [InlineData(0f)]
    [InlineData(0.5f)]
    [InlineData(1f)]
    public void ASoundNamingItsBodyIsNotShadowedByItWhereverTheBodyStands(float bodyAheadMetres)
    {
        var snap = WorldWithBus(bodyAheadMetres).GetSnapshot();
        var named = Voice(BusId);
        var path = Clear();
        float loss = VehicleShadow.Apply(ref path, snap, named.BodyId, Source, Ear, -1);
        Assert.Equal(0f, loss);
        Assert.Equal(1f, path.EqHigh);

        // The same sound naming no body is a stranger to the bus, and the control: the bus does shadow it.
        var stranger = Clear();
        float shadowed = VehicleShadow.Apply(ref stranger, snap, Voice(null).BodyId, Source, Ear, -1);
        Assert.True(shadowed > 3f, $"the control bus took only {shadowed:F1} dB off a sound that is not its own");
    }

    [Fact]
    public void AnOpenFpsVehicleStaysItsOwnBody()
    {
        var snap = WorldWithBus(0f).GetSnapshot();
        var car = new AudioSource(BusId);
        car.Set(new SourceSpec(), new SourceState { Position = Source });
        var path = Clear();
        Assert.Equal(0f, VehicleShadow.Apply(ref path, snap, car.BodyId, Source, Ear, -1));
    }

    [Fact]
    public void ASoundNamingABodyIsPutOutsideItsShellAndOneNamingNoneIsNot()
    {
        MachineRegistry.EnsureLoaded(Path.Combine(AppContext.BaseDirectory, "machines"));
        var pose = new TileSceneSet.VehiclePose(3, "school_bus", MachineRegistry.Shell("school_bus"), Vector3.Zero, Quaternion.Identity);
        var snap = new VehicleShells.Snapshot(new[] { pose });
        var engine = new Vector3(0.3f, 0.9f, 3.5f);
        var ear = new Vector3(12f, 1.0f, 3.5f);

        var named = new AudioSource(VoiceId);
        named.Set(new SourceSpec(), new SourceState(), body: 3);
        Assert.True(VehicleShells.Outside(snap, named.BodyId, engine, ear, out var outside, out var local));
        Assert.NotEqual(engine, outside);
        // What the worker is handed to place from its own pose: the point in the body's frame, whichever frame it was asked in.
        Assert.True(snap.TryPlace(3, local, out var placed));
        Assert.Equal(outside.X, placed.X, 3);

        var own = new AudioSource(3);
        own.Set(new SourceSpec(), new SourceState());
        Assert.True(VehicleShells.Outside(snap, own.BodyId, engine, ear, out var ownOutside, out _));
        Assert.Equal(outside, ownOutside);

        var none = new AudioSource(VoiceId);
        none.Set(new SourceSpec(), new SourceState());
        Assert.False(VehicleShells.Outside(snap, none.BodyId, engine, ear, out _, out _));
    }

    [Fact]
    public void APlayedSoundCarriesItsBodyToItsSource()
    {
        var played = new PlacedSound(new object(), HostedSounds.FirstId, "x", false, Vector3.Zero, 0f, 1f, 50f, 0.0);
        played.Fill();
        Assert.Equal(HostedSounds.FirstId, played.Source.BodyId);
        played.Body = BusId;
        played.Fill();
        Assert.Equal(BusId, played.Source.BodyId);
        played.Body = null;
        played.Fill();
        Assert.Equal(HostedSounds.FirstId, played.Source.BodyId);
    }
}
