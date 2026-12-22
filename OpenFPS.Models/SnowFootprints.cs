using System.Collections.Concurrent;
using System.Numerics;
using OpenFPS.Physics;

namespace OpenFPS.Models;

/// <summary>
/// Where a thing presses the snow (docs/SNOW_AND_TRACTION.md step 3), in its own frame, x right and z forward: a
/// vehicle at each of its wheels, front axle first and left before right as the wire has them; a walker at the one
/// point under it. The server and every client read the same, so they press the same cells (SnowTracks), and roll
/// the same wheels over the leaves (LitterField.Roll, step 5).
/// </summary>
public static class SnowFootprints
{
    /// <summary>A walker's feet, under its middle.</summary>
    public static readonly Vector2[] OnFoot = { Vector2.Zero };

    private static readonly ConcurrentDictionary<string, Vector2[]> Vehicles = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, float[]> VehicleTreads = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What presses for a thing whose emitter is <paramref name="soundId"/>: a known vehicle's wheels, or
    /// <see cref="OnFoot"/> for a body <paramref name="onFoot"/>; null for anything else. Trailers keep to the
    /// ground's own surface, as their wheels do (step 2), so press nothing yet.
    /// </summary>
    public static Vector2[]? Of(string? soundId, bool onFoot)
    {
        if (ModelKindTable.Is(soundId, ModelSynth.Trailer)) return null;
        if (ModelKindTable.KnownVehiclePreset(soundId) is { } preset)
            return Vehicles.GetOrAdd(preset, static p => Wheels(MachineRegistry.VehicleFor(p).Mechanics.Running));
        return onFoot ? OnFoot : null;
    }

    /// <summary>The width of each wheel's tread in <see cref="Of"/>'s order for a vehicle, metres; empty for anything else.</summary>
    public static float[] TreadsOf(string? soundId)
    {
        if (ModelKindTable.Is(soundId, ModelSynth.Trailer)) return Array.Empty<float>();
        return ModelKindTable.KnownVehiclePreset(soundId) is { } preset
            ? VehicleTreads.GetOrAdd(preset, static p => Treads(MachineRegistry.VehicleFor(p).Mechanics.Running))
            : Array.Empty<float>();
    }

    /// <summary>Each wheel's tread on the ground in <see cref="Wheels"/>'s order, metres: its tyre's width, a dual wheel's
    /// two side by side, as WheelDynamics takes it.</summary>
    public static float[] Treads(ChassisSpec chassis)
    {
        var widths = new List<float>();
        foreach (var axle in chassis.Axles)
            for (int side = 0; side < axle.Wheels; side++)
                widths.Add(axle.Tyre.WidthMm / 1000f * Math.Max(1, axle.TyresPerWheel));
        return widths.ToArray();
    }

    /// <summary>Each wheel of <paramref name="chassis"/>: half its axle's track to either side, or on the centre line
    /// for an axle of one wheel, at the axle's place along the body.</summary>
    public static Vector2[] Wheels(ChassisSpec chassis)
    {
        var points = new List<Vector2>();
        foreach (var axle in chassis.Axles)
        {
            float half = 0.5f * axle.TrackMetres;
            for (int side = 0; side < axle.Wheels; side++)
                points.Add(new Vector2(axle.Wheels == 1 ? 0f : side == 0 ? -half : half, axle.Z));
        }
        return points.ToArray();
    }
}
