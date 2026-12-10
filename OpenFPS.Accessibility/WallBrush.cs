using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Physics;
using OpenFPS.Sound;

namespace OpenFPS.Client.Core;

/// <summary>
/// Walking at a slant into a wall slides you along it; this is the sleeve brushing the wall while the slide lasts
/// (Cody, 2026-12-10: "keep sliding, but hear it"). It is a slide like a loose thing's on a floor (LooseContacts,
/// its contact solved in time): the wall as StruckThings reads it for a bump is the floor, the upper arm in its sleeve
/// is the thing, and the load is the arm's weight leaned at the share of the walk aimed at the wall. The slip is the
/// walk along the wall. Local only, like the bumps: others would need the server to find the contact itself.
/// </summary>
public sealed class WallBrush
{
    /// <summary>What meets the wall: the upper arm in a sleeve, long along the way, its weight the leading mass a bump
    /// strikes with (<see cref="WallBumps.LeadingMassKg"/>).</summary>
    public const string SleeveMaterial = "Fabric";
    public static readonly Vector3 SleeveSize = new(0.3f, 0.1f, 0.1f);
    public const float SleeveKg = WallBumps.LeadingMassKg;

    /// <summary>How long a brush rides without its contact, s: a step lost in a corner keeps the voice, and a stop is
    /// heard as one. The bumps' own steps say it each tick; a slide the server says waits for its packets, 0.25 s
    /// (ContactSlides.HeldSeconds), and a quarter second of sleeve after you stop was heard as late.</summary>
    public const double HeldSeconds = 0.1;

    /// <summary>A slide heard now: the thing it is heard on, its key, its slip in m/s and where it touches.</summary>
    public readonly record struct Brushing(int EntityId, string Key, float Slip, Vector3 Where);

    private int _entityId = -1;
    private string? _key;
    private Drop _on;
    private double _lastAt = double.NegativeInfinity;

    /// <summary>Forgets the slide: the next one is new, and so is its voice.</summary>
    public void Reset()
    {
        _entityId = -1;
        _key = null;
        _lastAt = double.NegativeInfinity;
    }

    /// <summary>
    /// One fresh step: the contact the bumps resolved (<see cref="WallBumps.Resolve"/>) and what it touched, and the
    /// body's velocity after the slide; a slide not met again within <see cref="HeldSeconds"/> has ended. Null
    /// when nothing is brushed: no contact, a person met, or too slow along it (<see cref="LooseContacts.StartSlipSpeed"/>
    /// to begin, <see cref="LooseContacts.StopSlipSpeed"/> to go on).
    /// Along one wall of many panels it stays on the first panel touched, so one slide is one voice; a different
    /// build (a glass door in the wall) is a new slide.
    /// </summary>
    public Brushing? Update(BodyContact? contact, in AcousticBody struck, Vector3 velocity, double now)
    {
        bool going = _key != null && now - _lastAt <= HeldSeconds;
        if (!going) Reset();
        if (contact is not { } c || WallBumps.MetAsBody(struck)) return null;
        float slip = Slip(c.Normal, velocity);
        if (slip < (going ? LooseContacts.StopSlipSpeed : LooseContacts.StartSlipSpeed)) return null;

        Vector3 where = WallBumps.TouchPoint(struck, c);
        var on = DropOf(struck, c, slip, where);
        if (_key == null || on.Floor != _on.Floor || on.FaceMaterial != _on.FaceMaterial || on.Gravity != _on.Gravity)
        {
            _on = on;
            _key = LooseContacts.Key(new LooseContact(on, Sheltered: true));
            _entityId = c.EntityId;
        }
        _lastAt = now;
        return new Brushing(_entityId, _key, MathF.Min(slip, LooseContacts.MaxSlipSpeed), where);
    }

    /// <summary>The speed along the wall: the body's level velocity less its part into the wall's face.</summary>
    public static float Slip(Vector3 normal, Vector3 velocity)
    {
        Vector3 n = new(normal.X, 0f, normal.Z);
        if (n.LengthSquared() < 1e-6f) return 0f;
        n = Vector3.Normalize(n);
        Vector3 v = new(velocity.X, 0f, velocity.Z);
        return (v - n * Vector3.Dot(v, n)).Length();
    }

    /// <summary>
    /// The slide as a drop's numbers: the wall as the bump reads it, a solid one the panel between its joints, its face
    /// its own material held at its edges over air (a wall stands, nothing backs it as the ground backs a slab), the sleeve dragged on it under the arm's weight
    /// times the share of the walk aimed at it, in tenths. Its face is never broomed for grip, so it is sheltered.
    /// </summary>
    public static Drop DropOf(in AcousticBody struck, BodyContact c, float slip, Vector3 where)
    {
        var local = Vector3.Transform(c.Normal, Quaternion.Inverse(struck.Rotation));
        var wall = StruckThings.Describe(struck.Material, struck.Size, local, struck.Build.LeafMetres,
                                         struck.Build.StudSpacingMetres, struck.Moves, isVehicle: struck.HasWheels, out _,
                                         form: struck.Form);
        // A solid wall moves at its joints and answers as the panel between them, as a slab does: a street's brick
        // front is one box of 78 m, which no wall rings as.
        if (!(wall.Support == StruckSupport.Built && wall.Cavity > 0f))
        {
            float panel = wall.Thickness * LooseContacts.JointSpacingPerThickness;
            wall = wall with { Length = MathF.Min(wall.Length, panel), Width = MathF.Min(wall.Width, panel) };
        }
        string face = string.IsNullOrEmpty(struck.Material) ? "Generic" : struck.Material;
        float lean = MathF.Max(0.1f, MathF.Round(c.Intent * 10f) / 10f);
        float start = Math.Clamp(MathF.Round(slip * 10f) / 10f, LooseContacts.StartSlipSpeed, LooseContacts.MaxSlipSpeed);
        return new Drop(wall, face, wall.Thickness, null, OnGround: false, SleeveMaterial,
                        new ItemShape(ItemShapeKind.Bar, SleeveSize), SleeveKg, start, Earth.StandardGravity * lean,
                        ImpactAcoustics.SeedFor(where, start) & 3);
    }
}
