using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// The engine's axes (x east, y up, z north, as FMOD's; players read height last, memory "player-coordinates") in
/// Filament's (x right, y up, z toward the viewer): east stays x, up stays y and north becomes -z. The engine's frame
/// is left-handed and Filament's right-handed, so the change is a mirror: a triangle's winding reverses with it.
/// </summary>
public static class Axes
{
    /// <summary>An engine position or direction in Filament's frame.</summary>
    public static Vector3 ToFilament(Vector3 game) => new(game.X, game.Y, -game.Z);

    /// <summary>A Filament position or direction in the engine's frame.</summary>
    public static Vector3 ToGame(Vector3 filament) => new(filament.X, filament.Y, -filament.Z);

    internal static float[] Array(Vector3 v) => new[] { v.X, v.Y, v.Z };
}
