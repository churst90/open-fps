using System.Numerics;

namespace OpenFPS.Physics;

/// <summary>
/// A person walking behind a pushed thing with both hands on its handle (docs/CONTACT_IN_TIME.md section 11, step 4):
/// what they mean to do (on, back or still; turning left, right or not; walking or running) made into where their
/// hands are each step, a <see cref="Hold"/> for <see cref="PushedThing.Push"/>.
///
/// <para>They face the way they mean to go and turn it as they steer; along it the hands move at their pace, and across
/// it they follow the handle and move as it does (section 15: behind a fixed axle the handle steers backwards, so a
/// person who carried their hands round their own curve would tip the cart). The hands never lead the handle by more
/// than <see cref="MaxLead"/>, so against a wall or a kerb the person pushes with the arms' force at that stretch and
/// is held back by what the thing will not do. Where the person's body stands is the host's (it meets walls too):
/// <see cref="Stood"/> keeps the hands within the arms' reach of it, so a person who cannot step back cannot pull,
/// and at the height they took the handle at above the floor they stand on.</para>
/// </summary>
public sealed class Pusher
{
    /// <summary>The pace pushing at a walk, m/s: the walk the cart was rendered and approved at in the lab
    /// (section 14), a person's ordinary walking speed.</summary>
    public const float WalkPace = 1.2f;

    /// <summary>The pace pushing at a run, m/s: the lab's run (section 14), where the castors flutter.</summary>
    public const float RunPace = 3f;

    /// <summary>The pace pulling it back, m/s: half the walk. A choice; a person walking backwards goes slower.</summary>
    public const float BackPace = 0.6f;

    /// <summary>How fast the person turns as they steer, radians a second: 60 degrees a second. A choice; a cart taken
    /// round an aisle end turns a quarter turn in a second or two.</summary>
    public const float TurnRate = 60f * MathF.PI / 180f;

    /// <summary>How long the pace takes to change, seconds: each of two lags in turn, so the pace sets off smoothly and
    /// is near what was meant within about a second, as the lab's minimum-jerk start was.</summary>
    public const float PaceLag = 0.2f;

    /// <summary>How far the hands may lead the handle along the way, metres: at <see cref="PushedThing.ArmStiffness"/>
    /// on both arms, 200 N, about what a person leans into a stuck cart with. A choice.</summary>
    public const float MaxLead = 0.2f;

    /// <summary>How far in front of the person's middle their hands hold the handle, metres: forearms forward, elbows
    /// bent (a forearm and hand are about 0.45 m). A choice.</summary>
    public const float Reach = 0.5f;

    /// <summary>How far the hands may stray from <see cref="Reach"/> before the person must step: a straightened or a
    /// tucked arm, metres.</summary>
    public const float ReachSlack = 0.15f;

    private readonly PushedThing _thing;
    private Vector3 _at, _way, _handle;
    private float _pace, _paceLagged, _turning;
    private readonly float _height;

    /// <summary>On (+1), back (-1) or still (0).</summary>
    public float Forward { get; set; }

    /// <summary>Turning to the right (+1), the left (-1) or not (0), as the game's yaw turns: +1 swings the way from
    /// the world's +Z toward +X.</summary>
    public float Turn { get; set; }

    /// <summary>Whether they run with it.</summary>
    public bool Run { get; set; }

    /// <summary>Which way the person faces along the floor, a unit vector.</summary>
    public Vector3 Way => _way;

    /// <summary>Where the person's middle belongs, on the floor behind their hands.</summary>
    public Vector3 Stand => new Vector3(_at.X, _thing.Foot.Y, _at.Z) - _way * Reach;

    /// <summary>The pace they are walking at now, m/s along <see cref="Way"/> (negative going back).</summary>
    public float Pace => _pace;

    /// <summary>Takes hold of <paramref name="thing"/> by its handle, facing the way it faces.</summary>
    public Pusher(PushedThing thing)
    {
        _thing = thing;
        _handle = _at = thing.Handle;
        _way = thing.Heading;
        _height = _at.Y - thing.Foot.Y;
    }

    /// <summary>Where the person's body stood after the host moved it: the hands are kept within reach of it, so a
    /// person held by a wall holds the thing too.</summary>
    public void Stood(Vector3 person)
    {
        _at.Y = person.Y + _height;
        var lead = _at - person;
        float along = Vector3.Dot(lead with { Y = 0f }, _way);
        float clamped = Math.Clamp(along, Reach - ReachSlack, Reach + ReachSlack);
        if (clamped == along) return;
        _at += _way * (clamped - along);
        // Held back (or pushed on) by the body: the pace is what the body managed, never faster than meant.
        if (MathF.Sign(clamped - along) != MathF.Sign(_pace)) _pace = _paceLagged = 0f;
    }

    /// <summary>The hands for the next step, from where the handle is now.</summary>
    public Hold Next()
    {
        float dt = BodyWorld.StepSeconds;
        var handle = _thing.Handle;
        float meant = Forward > 0f ? (Run ? RunPace : WalkPace) : Forward < 0f ? -BackPace : 0f;
        float follow = 1f - MathF.Exp(-dt / PaceLag);
        _paceLagged += (meant - _paceLagged) * follow;
        _pace += (_paceLagged - _pace) * follow;

        _turning = Turn * TurnRate;
        _way = Vector3.Normalize(Vector3.Transform(_way, Quaternion.CreateFromAxisAngle(Vector3.UnitY, _turning * dt)));
        // Across their facing the hands are where the handle is; along it they keep their own place.
        var ahead = _at - handle;
        ahead.Y = 0f;
        _at = handle + _way * Vector3.Dot(ahead, _way) + Vector3.UnitY * (_at.Y - handle.Y);
        _at += _way * (_pace * dt);

        // Never further ahead of (or behind) the handle than the arms' stretch: past it the person is held back.
        float lead = Vector3.Dot((_at - handle) with { Y = 0f }, _way);
        if (MathF.Abs(lead) > MaxLead)
        {
            _at -= _way * (lead - MathF.CopySign(MaxLead, lead));
            float handleSpeed = Vector3.Dot(handle - _handle, _way) / dt;
            _pace = _paceLagged = MathF.Sign(lead) == MathF.Sign(_pace) && MathF.Abs(handleSpeed) < MathF.Abs(_pace) ? handleSpeed : _pace;
        }

        var across = (handle - _handle) / dt;
        across -= _way * Vector3.Dot(across, _way) + Vector3.UnitY * across.Y;
        _handle = handle;
        return new Hold(_at, _way * _pace + across, _way, _turning);
    }
}
