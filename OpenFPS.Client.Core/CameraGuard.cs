using System.Numerics;
using OpenFPS.Acoustics;

namespace OpenFPS.Client.Core;

/// <summary>
/// What brings the audio camera home by itself (docs/OPEN_WORLD.md 7.1): the body is still in the world, and
/// anything that touches it, a hit, a shot, someone taking hold, a car coming at it, is a reason to be back in it.
/// Each rule is a pure question over what the client knows, so a test can ask it. A person walking up close is
/// not a reason to leave: it is said from the camera.
/// </summary>
public static class CameraGuard
{
    /// <summary>The body moved this far from where it stood when the camera went up, and not by its own
    /// doing (its keys are still): something has hold of it, pushed it or hit it, metres.</summary>
    public const float DisplacedMetres = 0.4f;

    /// <summary>A car this near and closing this fast on the body, metres and metres a second.</summary>
    public const float CarMetres = 14f, CarClosingSpeed = 3f;

    /// <summary>How far to one side of the body's place a car may pass and still be coming at it, metres.</summary>
    public const float CarMissMetres = 2.2f;

    /// <summary>A person this near the body is beside it; once past <see cref="ClearMetres"/> the next to come is
    /// said afresh.</summary>
    public const float BesideMetres = 1.8f, ClearMetres = 3.5f;

    /// <summary>Why the camera must come home, or null: health lost (a hit, a shot), or the body moved off its place.</summary>
    public static string? Touched(int healthWas, int healthNow, Vector3 bodyWas, Vector3 bodyNow)
    {
        if (healthNow < healthWas) return "you were hit";
        if (Vector3.Distance(bodyWas, bodyNow) > DisplacedMetres) return "something moved you";
        return null;
    }

    /// <summary>Whether something with wheels is closing on the body: near, fast, heading at it.</summary>
    public static bool CarComingAt(IAcousticWorld world, Vector3 body, int ownId)
    {
        for (int i = 0; i < world.MovingCount; i++)
        {
            var b = world.MovingAt(i);
            if (b.Id == ownId || SightKinds.Classify(b) is not (SightKind.Vehicle or SightKind.Train)) continue;
            Vector3 to = body - b.Position;
            float distance = to.Length();
            if (distance > CarMetres || distance < 1e-3f) continue;
            Vector3 flat = new(b.Velocity.X, 0f, b.Velocity.Z);
            float speed = flat.Length();
            if (speed < CarClosingSpeed) continue;
            Vector3 along = flat / speed;
            Vector3 ahead = new(to.X, 0f, to.Z);
            float closing = Vector3.Dot(flat, ahead) / MathF.Max(distance, 1e-3f);
            if (closing < CarClosingSpeed) continue;
            // How far to the side of its line the body lies.
            float miss = MathF.Abs(along.X * ahead.Z - along.Z * ahead.X);
            if (miss <= CarMissMetres) return true;
        }
        return false;
    }

    /// <summary>The nearest person to the body (not the body itself), metres, or infinity.</summary>
    public static float NearestPerson(IAcousticWorld world, Vector3 body, int ownId)
    {
        float best = float.PositiveInfinity;
        for (int i = 0; i < world.MovingCount; i++)
        {
            var b = world.MovingAt(i);
            if (b.Id == ownId || !Sightline.IsPerson(b)) continue;
            float d = Vector2.Distance(new Vector2(b.Position.X, b.Position.Z), new Vector2(body.X, body.Z));
            if (MathF.Abs(b.Position.Y - body.Y) < 2.5f && d < best) best = d;
        }
        return best;
    }
}
