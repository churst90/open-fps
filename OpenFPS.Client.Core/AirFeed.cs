using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Environment;
using OpenFPS.Physics;

namespace OpenFPS.Client.Core;

/// <summary>
/// A client's moving air (docs/PHYSICS_BOUNDARY.md 5.2, 5.4 and 18.20, decisions 4 and 6): each
/// client builds the field from the bodies its snapshot holds, near its listeners only, and casts the
/// shelter fan off the thread that places sounds. The finished <see cref="AirWorld"/> is swapped into
/// the world's weather whole, so the mixer reads either the last frame's air or none, never half a
/// list. With the lever off nothing is built and the readers keep their weather-only path.
/// </summary>
internal sealed class AirFeed
{
    /// <summary>The seed of the client's buffet. Each client may differ in the wake's eddies; only the
    /// field's mean disturbance has to be heard alike, and no client sends its air anywhere.</summary>
    private static readonly uint Seed = AirField.SeedOf("moving-air");

    /// <summary>OPENFPS_MOVING_AIR=1 turns the reader of the moving air on in the game; the lab sets the
    /// lever on its own world instead. Off by default until Cody has heard the renders.</summary>
    private static readonly bool FromEnvironment =
        System.Environment.GetEnvironmentVariable("OPENFPS_MOVING_AIR") == "1";

    /// <summary>How often the field is rebuilt while the snapshot changes, s.</summary>
    private const double RebuildSeconds = 0.125;

    /// <summary>How far the ear may move before the field is rebuilt, m.</summary>
    private const float RebuildMetres = 2f;

    private readonly AirShelterCache _shelter = new();
    private Task<AirWorld>? _building;
    private long _generation;
    private double _builtAt = double.NegativeInfinity;
    private Vector3 _builtAtEar;

    /// <summary>Whether this client reads the moving air at all: the lever or the environment's switch.</summary>
    public static bool Enabled(OpenFPS.Sound.Core.LabLevers lab) => lab.MovingAir || FromEnvironment;

    /// <summary>
    /// Called where sounds are placed, once a frame: starts a rebuild in the background when the air is
    /// stale, and lets go of the published air when the lever is off. It builds nothing on this thread.
    /// </summary>
    public void Update(WorldSnapshot world, Vector3 ear, WorldWeather weather, bool enabled, double seconds)
    {
        if (!enabled)
        {
            weather.Air = null;
            return;
        }
        bool due = weather.Air == null
                   || seconds - _builtAt >= RebuildSeconds
                   || Vector3.DistanceSquared(ear, _builtAtEar) > RebuildMetres * RebuildMetres;
        if (!due || (_building != null && !_building.IsCompleted)) return;

        var air = weather.Wind.At(seconds);
        var (dx, dz) = air.Downwind;
        var upwind = new Vector3(-dx, 0f, -dz);
        long generation = ++_generation;
        _builtAt = seconds;
        _builtAtEar = ear;
        var snapshot = world;
        _building = OpenFPS.Native.Platform.WorkPool.Current.Run(OpenFPS.Native.Platform.JobClass.Build, () =>
        {
            var field = Build(snapshot, ear);
            var shelter = _shelter.At(snapshot.Geometry, ear, upwind, seconds);
            var made = new AirWorld(field, 1f - shelter.Factor);
            // A newer request owns the weather by now; this one is only a frame late.
            if (generation == Volatile.Read(ref _generation)) weather.Air = made;
            return made;
        });
    }

    /// <summary>The movers within earshot of the ear, and the shelter fan at it. Runs off the placement thread.</summary>
    private static AirField Build(WorldSnapshot world, Vector3 ear)
    {
        var field = new AirField(Seed);
        float reach = AirField.MaxReachMetres;
        foreach (var snap in world.DynamicEntities)
        {
            // A seated body rides its vehicle's air; the vehicle is the mover.
            if (snap.Definition?.RidingEntityId >= 0) continue;
            Vector3 velocity = snap.Velocity;
            float speed = MathF.Sqrt(velocity.X * velocity.X + velocity.Z * velocity.Z);
            if (!(speed > AirField.MinimumSpeed)) continue;
            var size = snap.Definition?.Collider.Size ?? Vector3.Zero;
            if (!(size.X > 0f) || !(size.Y > 0f) || !(size.Z > 0f)) continue;
            var centre = new Vector3(snap.Transform.Position.X,
                                     snap.Transform.Position.Y + 0.5f * size.Y,
                                     snap.Transform.Position.Z);
            var delta = centre - ear;
            if (delta.X * delta.X + delta.Z * delta.Z > reach * reach) continue;
            var forward = Vector3.Transform(Vector3.UnitZ, snap.Transform.Rotation);
            float heading = MathF.Atan2(forward.X, forward.Z);
            field.Add(AirMover.Of(snap.Id, centre, size, heading, velocity));
        }
        return field;
    }
}
