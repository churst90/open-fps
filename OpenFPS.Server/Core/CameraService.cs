using System.Numerics;
using Arch.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using Serilog;

namespace OpenFPS.Server.Core;

/// <summary>
/// Holds the audio camera a client says it has to the rules it moves it by (docs/OPEN_WORLD.md 7.1):
/// <see cref="CameraRules"/>, from the body's eyes. The server uses the place for nothing yet and tells the
/// client nothing; keeping it honest is what lets a later use trust it. A refused place is not kept and
/// the account's abuse log says so.
/// </summary>
public sealed class CameraService
{
    private readonly MapManager _maps;
    private readonly AbuseLog? _abuse;

    public CameraService(MapManager maps, AbuseLog? abuse = null)
    {
        _maps = maps;
        _abuse = abuse;
    }

    /// <summary>Takes the client's place; false when it broke a rule (the camera is then at home as far as the server knows).</summary>
    public bool Accept(UserSession session, CameraPlace place)
    {
        if (!place.Up) { session.CameraAt = null; return true; }
        if (!_maps.TryGetMap(session.CurrentMapId, out var world, out _, out var grid, out _)
            || session.Entity == Entity.Null || !world.IsAlive(session.Entity) || !world.Has<Transform>(session.Entity))
        {
            session.CameraAt = null;
            return false;
        }
        Vector3 eye = world.Get<Transform>(session.Entity).Position + new Vector3(0f, CombatService.EyeHeight, 0f);
        var view = ServerPhysicsView.Of(world, grid);
        if (CameraRules.Allows(view, session.Entity.Id, eye, place.At, CameraRules.ServerSlack))
        {
            session.CameraAt = place.At;
            session.CameraYaw = float.IsFinite(place.Yaw) ? place.Yaw : 0f;
            return true;
        }
        session.CameraAt = null;
        _abuse?.Note(session.Username, "camera", $"camera at {place.At} is outside the rules");
        Log.Debug("{User}'s camera at {At} refused", session.Username, place.At);
        return false;
    }
}
