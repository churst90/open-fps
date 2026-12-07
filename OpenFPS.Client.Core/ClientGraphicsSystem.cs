using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Graphics;

namespace OpenFPS.Client.Core;

/// <summary>
/// The pictures' side of the client, beside <see cref="ClientAudioSystem"/> (docs/GRAPHICS.md section 4). The head
/// owns the window and its <see cref="Renderer"/>; this publishes what the camera sees once a tick, and the render
/// thread reads the latest before each frame. Off, no renderer is attached and a tick costs one null check.
/// </summary>
public sealed class ClientGraphicsSystem
{
    /// <summary>How far from the eye a moving thing is drawn, metres: past it, a person is under a pixel.</summary>
    public const float BodyRangeMetres = 400f;

    private readonly LocalPlayerState _state;
    private Renderer? _renderer;
    private WorldPicture _picture = new();
    private Pose? _pose;
    private Frame? _frame;
    // Set by the render thread when it has drawn the last frame published: the game loop spins faster than frames
    // are drawn, and a frame nobody draws is not worth making.
    private volatile bool _taken = true;
    private readonly Dictionary<(Vector3 Size, string Material), MeshAsset> _boxes = new();
    private readonly Dictionary<Vector3, MeshAsset> _people = new();

    /// <summary>Where the eye is and which way it looks, in the engine's frame.</summary>
    public sealed record Pose(Vector3 Eye, Vector3 Forward);

    /// <summary>What the render thread draws: the world's triangles and the bodies in it, as one tick left them.</summary>
    public sealed record Frame(TriangleWorld? World, IReadOnlyList<WorldPicture.Body> Bodies);

    public ClientGraphicsSystem(LocalPlayerState state) => _state = state;

    /// <summary>Whether a renderer is drawing for this session.</summary>
    public bool Attached => _renderer != null;

    /// <summary>Starts following the player in a head's renderer. On the head's thread.</summary>
    public void Attach(Renderer renderer)
    {
        Publish();
        // A new renderer has a new scene: nothing drawn in an old one is in it.
        _picture = new WorldPicture();
        renderer.EveryFrame = Draw;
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
    /// (docs/OPEN_WORLD.md 7.1) the ears are there, and so is the picture. With a snapshot, the world and
    /// everyone in it but <paramref name="ownId"/>, once for each frame drawn.
    /// </summary>
    public void Update(Pose? audioCamera = null, WorldSnapshot? snapshot = null, int ownId = -1)
    {
        if (_renderer == null) return;
        Publish(audioCamera);
        if (snapshot != null && _taken)
        {
            _taken = false;
            Volatile.Write(ref _frame, new Frame(snapshot.Geometry, BodiesOf(snapshot, ownId, Current!.Eye)));
        }
    }

    /// <summary>What the render thread will draw from next.</summary>
    internal Pose? Current => Volatile.Read(ref _pose);

    /// <summary>The world and bodies the render thread will draw next.</summary>
    internal Frame? CurrentFrame => Volatile.Read(ref _frame);

    private void Publish(Pose? audioCamera = null) => Volatile.Write(ref _pose, audioCamera ?? EyeOf(_state));

    /// <summary>
    /// The camera where the listener is: the smoothed position at the ears' height, facing the way the player
    /// turns. The same rotation the audio places the ears with, so the picture shows where the sound comes from.
    /// </summary>
    public static Pose EyeOf(LocalPlayerState state)
        => new(state.VisualPosition + new Vector3(0f, state.EyeHeight, 0f), Vector3.Transform(Vector3.UnitZ, state.Rotation));

    private void Draw(Scene scene)
    {
        if (Volatile.Read(ref _frame) is { } frame) _picture.Update(scene, frame.World, frame.Bodies);
        _taken = true;
        if (Volatile.Read(ref _pose) is { } pose) Look(scene, pose);
    }

    /// <summary>
    /// What moves, and the solids the triangle world does not hold, within <see cref="BodyRangeMetres"/> of
    /// <paramref name="eye"/>: a vehicle as its kind's shell, a person as a figure their collider's size, anything
    /// else as the box it collides as. Markers and triggers are not things, and are left out.
    /// </summary>
    public IReadOnlyList<WorldPicture.Body> BodiesOf(WorldSnapshot snapshot, int ownId, Vector3 eye)
    {
        var bodies = new List<WorldPicture.Body>();
        float r2 = BodyRangeMetres * BodyRangeMetres;
        foreach (var s in snapshot.DynamicEntities) Add(s);
        foreach (int id in snapshot.UnindexedStatics)
            if (snapshot.Entities.TryGetValue(id, out var s)) Add(s);
        return bodies;

        void Add(in EntitySnapshot s)
        {
            if (s.Id == ownId || s.Unplaced || s.Definition is not { } def) return;
            var at = s.Transform.Position;
            if (Vector3.DistanceSquared(at, eye) > r2) return;
            if (BodyOf(def) is { } shape) bodies.Add(new WorldPicture.Body(s.Id, shape.Mesh, shape.Materials, at, s.Transform.Rotation));
        }
    }

    private (MeshAsset Mesh, IReadOnlyList<string> Materials)? BodyOf(OpenFPS.Common.Networking.EntityDefinition def)
    {
        switch (def.Type)
        {
            case EntityType.Player or EntityType.NPC:
            {
                var size = def.Collider.Size;
                if (!(size.Y > 0f)) size = Figures.PersonSize;
                if (!_people.TryGetValue(size, out var person)) _people[size] = person = Figures.Person(size);
                return (person, Figures.PersonMaterials);
            }
            case EntityType.Beacon or EntityType.Trigger or EntityType.None:
                return null;
        }
        if (OpenFPS.Models.ModelKindTable.KnownVehiclePreset(def.SoundEmitter.SoundId) is { } preset)
        {
            try
            {
                var shell = OpenFPS.Models.MachineRegistry.Shell(preset);
                return (shell.Shell.Mesh, shell.Materials);
            }
            catch (Exception) { }
        }
        var box = def.Collider.Size;
        if (!(box.X > 0f && box.Y > 0f && box.Z > 0f) || (!def.Collider.IsSolid && def.Type == EntityType.StaticObject)) return null;
        string material = def.Material.Material ?? "";
        if (!_boxes.TryGetValue((box, material), out var mesh)) _boxes[(box, material)] = mesh = Figures.Box(box);
        return (mesh, new[] { material });
    }

    /// <summary>Points the camera: a vertical field of view of 60 degrees, as a first-person game's.</summary>
    public static void Look(Scene scene, Pose pose) => scene.Camera(pose.Eye, pose.Eye + pose.Forward);

    /// <summary>
    /// The light of the stage-2 scene: a sky's colour and a sun high in the south-west, exposed as a sunny day is
    /// (docs/GRAPHICS.md, stage 2). Stage 3 takes the sun from astronomy and the sky from the weather.
    /// </summary>
    public static void Build(Scene scene)
    {
        scene.Exposure();
        scene.Sun(travel: new Vector3(0.4f, -1f, 0.5f), lux: 100_000f, color: new Vector3(1f, 0.96f, 0.9f));
        scene.Sky(color: new Vector3(0.25f, 0.45f, 0.9f), ambientLux: 20_000f);
    }
}
