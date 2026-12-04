using System.Numerics;

namespace OpenFPS.Common;

/// <summary>
/// A way in or out as the entrance rule reads it: what it is called, whether it is an exit beacon or a door
/// leaf, the regions either side, and its box. The host fills it from what it holds (a client its acoustic
/// bodies, the server its entities), so both name and test the same openings.
/// </summary>
public readonly record struct EntranceBody(
    int Id, string Name, bool Exit, bool Door,
    int RegionAId, int RegionBId,
    Vector3 Position, Quaternion Rotation, Vector3 Size);

/// <summary>The world an entrance rule asks: what its regions are, and whether a person's feet find a floor.</summary>
public interface IEntranceWorld
{
    /// <summary>Whether a region is the open air: the outside region, or one not declared indoors.</summary>
    bool Outdoors(int regionId);

    /// <summary>A region's friendly name, or null for none.</summary>
    string? RegionName(int regionId);

    /// <summary>Whether a body standing with its feet at <paramref name="above"/> minus the step finds a floor
    /// within a step above or below that sill: a person can stand there.</summary>
    bool FloorNear(Vector3 above, float step, int ownId);
}

/// <summary>
/// Whether an opening is an entrance, from what it joins, not what it is called (docs/SPECIAL_CASES_AUDIT.md,
/// "Entrances (S9)"): an exit beacon, or an opening with the open air on one side and a room on the other. A
/// door is made to be walked through; an opening with no leaf is one where a person can, so a car park's open
/// side over its parapet is not a way in and a barn's doorway is.
/// </summary>
public static class Entrances
{
    /// <summary>How far below an opening's sill the floor may be on either side for a person to walk through it,
    /// metres: a step.</summary>
    public const float SillStepMetres = 0.5f;

    /// <summary>Whether this opening is a way in or out.</summary>
    public static bool IsEntrance(IEntranceWorld world, in EntranceBody e)
    {
        if (e.Exit) return true;
        int a = e.RegionAId, b = e.RegionBId;
        if (a == b || world.Outdoors(a) == world.Outdoors(b)) return false;
        return e.Door || WalkedThrough(world, e);
    }

    /// <summary>Whether a person can walk through an opening: a floor within a step of its sill on both sides. Its
    /// frame is X across, Y up and Z through.</summary>
    public static bool WalkedThrough(IEntranceWorld world, in EntranceBody e)
    {
        var size = e.Size;
        if (size.Y <= 0f) return false;
        var turn = e.Rotation.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(e.Rotation);
        var up = Vector3.Transform(Vector3.UnitY, turn);
        var through = Vector3.Transform(Vector3.UnitZ, turn);
        var sill = e.Position - up * (size.Y * 0.5f);
        foreach (float side in new[] { -1f, 1f })
        {
            var above = sill + through * (side * (size.Z * 0.5f + 0.4f)) + new Vector3(0f, SillStepMetres, 0f);
            if (!world.FloorNear(above, SillStepMetres, e.Id)) return false;
        }
        return true;
    }

    /// <summary>An entrance as it is said: a door or an exit by its name, and an opening with no leaf by the room it
    /// is the way into ("Hangar entrance").</summary>
    public static string Name(IEntranceWorld world, in EntranceBody e)
    {
        string name = e.Name?.Trim() ?? "";
        if (e.Door || e.Exit)
            return name.Length > 0 ? name : "something";
        int room = world.Outdoors(e.RegionAId) ? e.RegionBId : e.RegionAId;
        string? roomName = world.RegionName(room)?.Trim();
        return !string.IsNullOrEmpty(roomName) ? $"{roomName} entrance" : name.Length > 0 ? name : "something";
    }
}
