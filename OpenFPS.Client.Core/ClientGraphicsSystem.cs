using System.Numerics;
using OpenFPS.Graphics;

namespace OpenFPS.Client.Core;

/// <summary>
/// The pictures' side of the client, beside <see cref="ClientAudioSystem"/> (docs/GRAPHICS.md section 4). The head
/// owns the window and its <see cref="Renderer"/>; this publishes what the camera sees once a tick, and the render
/// thread reads the latest before each frame. Off, no renderer is attached and a tick costs one null check.
/// </summary>
public sealed class ClientGraphicsSystem
{
    private readonly LocalPlayerState _state;
    private Renderer? _renderer;
    private Pose? _pose;

    /// <summary>Where the eye is and which way it looks, in the engine's frame.</summary>
    public sealed record Pose(Vector3 Eye, Vector3 Forward);

    public ClientGraphicsSystem(LocalPlayerState state) => _state = state;

    /// <summary>Whether a renderer is drawing for this session.</summary>
    public bool Attached => _renderer != null;

    /// <summary>Starts following the player in a head's renderer. On the head's thread.</summary>
    public void Attach(Renderer renderer)
    {
        Publish();
        renderer.EveryFrame = Frame;
        _renderer = renderer;
    }

    /// <summary>Stops publishing; the head disposes the renderer.</summary>
    public void Detach()
    {
        if (_renderer != null) _renderer.EveryFrame = null;
        _renderer = null;
    }

    /// <summary>
    /// The game loop's tick: the camera at the ears, turned as the listener is. With the audio camera up
    /// (docs/OPEN_WORLD.md 7.1) the ears are there, and so is the picture.
    /// </summary>
    public void Update(Pose? audioCamera = null)
    {
        if (_renderer == null) return;
        Publish(audioCamera);
    }

    /// <summary>What the render thread will draw from next.</summary>
    internal Pose? Current => Volatile.Read(ref _pose);

    private void Publish(Pose? audioCamera = null) => Volatile.Write(ref _pose, audioCamera ?? EyeOf(_state));

    /// <summary>
    /// The camera where the listener is: the smoothed position at the ears' height, facing the way the player
    /// turns. The same rotation the audio places the ears with, so the picture shows where the sound comes from.
    /// </summary>
    public static Pose EyeOf(LocalPlayerState state)
        => new(state.VisualPosition + new Vector3(0f, state.EyeHeight, 0f), Vector3.Transform(Vector3.UnitZ, state.Rotation));

    private void Frame(Scene scene)
    {
        if (Volatile.Read(ref _pose) is { } pose) Look(scene, pose);
    }

    /// <summary>Points the camera: a vertical field of view of 60 degrees, as a first-person game's.</summary>
    public static void Look(Scene scene, Pose pose) => scene.Camera(pose.Eye, pose.Eye + pose.Forward);

    /// <summary>
    /// The stage-1 scene: nothing but the sky's colour, exposed as a sunny day is (docs/GRAPHICS.md, stage 1). The
    /// world comes in stage 2, the sky from the sun and the weather in stage 3.
    /// </summary>
    public static void Build(Scene scene)
    {
        scene.Exposure();
        scene.Sky(color: new Vector3(0.25f, 0.45f, 0.9f), ambientLux: 20_000f);
    }
}
