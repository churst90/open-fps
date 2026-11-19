using System.Numerics;

namespace OpenFPS.Sound;

/// <summary>
/// The places on a standing body where the sounds it makes are made, in the body's own frame: x right, y up
/// from the feet, z forward. One declaration, so a sound's point moves with the body and every maker means
/// the same place. The numbers are the approved ones, kept exactly: the hands that hold a gun sit a little
/// nearer the chest than the hands that hold a thing in both, a clap a little nearer again, and a thing put
/// into the hands lower. They are separate points until Cody decides they should be one.
/// </summary>
public static class BodyPoints
{
    /// <summary>The hand a thing is held in, right and left.</summary>
    public static readonly Vector3 RightHand = new(0.25f, 1.25f, 0.35f);
    public static readonly Vector3 LeftHand = new(-0.25f, 1.25f, 0.35f);

    /// <summary>The hands working a gun: a reload, a selector, a bolt, a dry fire.</summary>
    public static readonly Vector3 Hands = new(0f, 1.25f, 0.35f);

    /// <summary>Something held in both hands: a rifle's fore-end and grip.</summary>
    public static readonly Vector3 BothHands = new(0f, 1.25f, 0.45f);

    /// <summary>Two hands meeting: a clap.</summary>
    public static readonly Vector3 Clap = new(0f, 1.25f, 0.3f);

    /// <summary>A thing put into the hands: the receiver's hands.</summary>
    public static readonly Vector3 HandOver = new(0f, 1.2f, 0.3f);

    /// <summary>The middle of a standing body, where a thing done to it is seen.</summary>
    public static readonly Vector3 Torso = new(0f, 1.2f, 0f);

    /// <summary>A gun's muzzle, held at eye line, in front of the chest.</summary>
    public static readonly Vector3 Muzzle = new(0f, 1.5f, 0.5f);

    /// <summary>How high a standing adult's mouth is above their feet, metres.</summary>
    public const float MouthHeight = 1.55f;
    /// <summary>A mouth, a little in front of the face so a line is not inside the head.</summary>
    public static readonly Vector3 Mouth = new(0f, MouthHeight, 0.1f);

    /// <summary>A device carried at the hip: a teleporter's charger and ready tone.</summary>
    public static readonly Vector3 Hip = new(0.2f, 1.0f, 0.1f);
}
