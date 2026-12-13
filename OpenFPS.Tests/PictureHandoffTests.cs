using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The pictures' per-tick work runs on a thread of its own now. What it fills there from one snapshot must be the
/// frame the game loop filled in line before: the same bodies, corners, wheels, fittings and car lights, field by
/// field, from the same inputs.
/// </summary>
public class PictureHandoffTests
{
    private static EntitySnapshot Car(int id, string sound, Vector3 at, Quaternion turn)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2f, 1.55f, 5.1f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = sound },
        };
        var wheels = new WheelState[4];
        for (int i = 0; i < wheels.Length; i++)
            wheels[i] = WheelState.Encode(3500f, 80f, 0f, 0f, RoadSurfaces.IndexOf("Asphalt"), 0.4f,
                                          waterMm: 1f, travel: 0.01f, swivel: 0.2f);
        return new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = at, Rotation = turn }, Wheels = wheels };
    }

    private static WorldSnapshot Snapshot()
    {
        var snap = new WorldSnapshot();
        var police = Car(9, "engine:police_interceptor", new Vector3(4f, 0.2f, 22f), Quaternion.Identity);
        police.Signals = (byte)(VehicleSignalBits.Encode(true, false, true, SirenMode.Wail) | VehicleSignalBits.Brake);
        snap.DynamicEntities.Add(police);
        snap.DynamicEntities.Add(Car(10, "engine:nascar_v8", new Vector3(-12f, 0.2f, 9f),
                                     Quaternion.CreateFromAxisAngle(Vector3.UnitY, 0.7f)));
        return snap;
    }

    [Fact]
    public void A_frame_filled_on_the_pictures_thread_is_the_frame_filled_in_line()
    {
        var snap = Snapshot();
        var eye = new Vector3(0f, 1.7f, 0f);
        var forward = Vector3.UnitZ;
        const double now = 100.0;
        const double worldSeconds = 50.0;

        var inLine = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = true, Runner = work => work() };
        inLine.SetWorldTime(0f, 172, nowSeconds: now - 1.0);   // night: the cars' lamps are on
        var lights = new List<CarLights.Light>();
        var bodies = inLine.BodiesOf(snap, -1, eye, now, lights, forward);

        var handed = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = true, Runner = work => work() };
        handed.SetWorldTime(0f, 172, nowSeconds: now - 1.0);
        handed.AttachCpu();
        handed.Update(new ClientGraphicsSystem.Pose(eye, forward), snap, -1, now, null, worldSeconds);
        // The game loop's own tick only posed the camera and handed over.
        Assert.Equal(forward, handed.Current!.Forward);
        Assert.True(handed.PicturesIdleForTest(), "the pictures did not finish the handoff");

        var frame = handed.CurrentFrame;
        Assert.NotNull(frame);
        Assert.Equal(eye, frame!.Eye!.Value);
        Assert.Equal(bodies.Count, frame.Bodies.Count);
        for (int i = 0; i < bodies.Count; i++) SameBody(bodies[i], frame.Bodies[i]);
        Assert.Equal(lights.Count, frame.CarLights!.Count);
        for (int i = 0; i < lights.Count; i++) Assert.Equal(lights[i], frame.CarLights[i]);
        Assert.Null(handed.CurrentFireFrame);
    }

    [Fact]
    public void No_work_is_done_after_detach()
    {
        var snap = Snapshot();
        var pictures = new ClientGraphicsSystem(new LocalPlayerState()) { Runner = work => work() };
        pictures.AttachCpu();
        pictures.Update(new ClientGraphicsSystem.Pose(new Vector3(0f, 1f, 0f), Vector3.UnitZ), snap, -1, 100.0, null, 50.0);
        Assert.True(pictures.PicturesIdleForTest());
        var before = pictures.CurrentFrame;
        pictures.Detach();
        pictures.Update(new ClientGraphicsSystem.Pose(new Vector3(0f, 1f, 0f), Vector3.UnitZ), snap, -1, 101.0, null, 50.0);
        Assert.True(pictures.PicturesIdleForTest());
        Assert.Same(before, pictures.CurrentFrame);
    }

    private static void SameBody(in WorldPicture.Body a, in WorldPicture.Body b)
    {
        Assert.Equal(a.Id, b.Id);
        // The same mesh by its contents' hash: each system builds its own copy of the shell.
        Assert.Equal(a.Shape.Hash, b.Shape.Hash);
        Assert.Equal(a.Materials, b.Materials);
        Assert.Equal(a.Position, b.Position);
        Assert.Equal(a.Rotation, b.Rotation);
        Assert.Equal(a.Paint, b.Paint);
        Assert.Equal(a.PaintedSurfaces, b.PaintedSurfaces);
        Assert.Equal(a.Coats, b.Coats);
        Assert.Equal(a.Rim, b.Rim);
        Assert.Equal(a.Ready, b.Ready);
        Assert.Equal(a.Wheels?.Count, b.Wheels?.Count);
        if (a.Wheels != null)
            for (int i = 0; i < a.Wheels.Count; i++) Assert.Equal(a.Wheels[i], b.Wheels![i]);
        Assert.Equal(a.Parts?.Count, b.Parts?.Count);
        if (a.Parts != null)
            for (int i = 0; i < a.Parts.Count; i++) Assert.Equal(a.Parts[i], b.Parts![i]);
        Assert.Equal(a.Walk?.Parts, b.Walk?.Parts);
    }
}
