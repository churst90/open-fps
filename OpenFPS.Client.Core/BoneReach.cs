using System.Numerics;

namespace OpenFPS.Client.Core;

/// <summary>
/// Which people can be seen this frame, or can put a shadow where something is seen, so that only they have their bones
/// uploaded (docs/GRAPHICS.md, stage 9, people): every upload and every skinned draw is paid for on Filament's driver
/// thread, and a person behind the eye or out of every shadowed lamp's reach shows no pixel whatever pose they hold. The
/// tests are all conservative: a person kept when in doubt, the view widened by <see cref="PadDegrees"/> for a turn made
/// between the fill and the frame, and every sphere's radius the person's own. Used on the pictures' work thread only.
/// </summary>
public sealed class BoneReach
{
    /// <summary>The camera's vertical half angle, degrees (Scene.Camera's 60 degree field).</summary>
    public const float VerticalHalfDegrees = 30f;

    /// <summary>How far past the view's edge a person still counts, degrees: a fast turn between a fill and its frame.</summary>
    public const float PadDegrees = 30f;

    /// <summary>People this near are always kept, m: the eye turning on the spot sees them at once.</summary>
    public const float NearMetres = 4f;

    /// <summary>A person's reach round the point they are taken at, m: arms out and a step's lean.</summary>
    public const float PersonRadius = 1.3f;

    private Vector3 _eye, _forward, _right, _up;
    private float _halfH, _halfV;
    private bool _everything;
    private readonly List<(Vector3 At, Vector3 Axis, float Outer, float Reach)> _spots = new();
    private bool _sun;
    private Vector3 _sunRay;
    private float _sunLength;

    /// <summary>Starts a frame's question: the eye, the way it faces, and the picture's width over its height.</summary>
    public void Begin(Vector3 eye, Vector3 forward, float aspect)
    {
        _eye = eye;
        _spots.Clear();
        _sun = false;
        float len = forward.Length();
        _forward = len > 1e-6f ? forward / len : Vector3.UnitZ;
        // Looking straight up or down leaves no side to measure from: everyone counts.
        _everything = MathF.Abs(_forward.Y) > 0.98f || !float.IsFinite(aspect) || aspect <= 0f;
        _right = Vector3.Normalize(Vector3.Cross(_forward, Vector3.UnitY));
        _up = Vector3.Cross(_right, _forward);
        float a = Math.Clamp(aspect, 1f, 4f);
        float vertical = (VerticalHalfDegrees + PadDegrees) * MathF.PI / 180f;
        float horizontal = MathF.Atan(MathF.Tan(VerticalHalfDegrees * MathF.PI / 180f) * a) + PadDegrees * MathF.PI / 180f;
        _halfH = horizontal;
        _halfV = vertical;
    }

    /// <summary>Adds a spot light that casts a shadow: kept only if what it lights can reach the view.</summary>
    public void AddSpot(Vector3 at, Vector3 axis, float outerRadians, float reachMetres)
    {
        if (reachMetres <= 0f || !InView(at, reachMetres)) return;
        float len = axis.Length();
        _spots.Add((at, len > 1e-6f ? axis / len : Vector3.UnitY, outerRadians + 5f * MathF.PI / 180f, reachMetres));
    }

    /// <summary>
    /// Adds the sun's (or the moon's) shadow: <paramref name="toLight"/> points at it, and a shadow reaches
    /// <paramref name="farMetres"/> from the caster at most, which is how far the shadow map draws.
    /// </summary>
    public void AddSun(Vector3 toLight, float farMetres)
    {
        float len = toLight.Length();
        if (len < 1e-6f || farMetres <= 0f) return;
        var to = toLight / len;
        _sun = true;
        _sunRay = -to;
        // Down to a few metres under the foot (a slope, a step) where the light comes from above, else the whole map.
        _sunLength = to.Y > 0.02f ? Math.Min(farMetres, (PersonHeight + 3f) / to.Y) : farMetres;
    }

    /// <summary>A person's height, m: where their head's shadow starts.</summary>
    private const float PersonHeight = 1.9f;

    /// <summary>
    /// Whether the person standing at <paramref name="feet"/> can be seen, or put a shadow on something seen, so their
    /// pose is worth uploading.
    /// </summary>
    public bool Needs(Vector3 feet)
    {
        if (_everything) return true;
        var centre = feet + new Vector3(0f, 0.5f * PersonHeight, 0f);
        if (InView(centre, PersonRadius)) return true;
        foreach (var (at, axis, outer, reach) in _spots)
            if (InCone(centre, at, axis, outer, reach)) return true;
        if (_sun)
        {
            var head = feet + new Vector3(0f, PersonHeight, 0f);
            // Samples closer than their radii, so a shadow's line cannot slip between them.
            for (float t = 0f; t <= _sunLength; t += SunStepMetres)
                if (InView(head + _sunRay * t, SunStepMetres)) return true;
        }
        return false;
    }

    private const float SunStepMetres = 3f;

    // A sphere that touches the widened view. A sphere holding the eye, or nearer than NearMetres past it, always does.
    private bool InView(Vector3 c, float radius)
    {
        var d = c - _eye;
        float dist = d.Length();
        if (dist <= NearMetres + radius) return true;
        float z = Vector3.Dot(d, _forward), x = Vector3.Dot(d, _right), y = Vector3.Dot(d, _up);
        float slack = MathF.Asin(Math.Min(1f, radius / dist));
        return MathF.Atan2(MathF.Abs(x), z) - slack <= _halfH && MathF.Atan2(MathF.Abs(y), z) - slack <= _halfV;
    }

    private static bool InCone(Vector3 c, Vector3 at, Vector3 axis, float outerRadians, float reach)
    {
        var v = c - at;
        float dist = v.Length();
        if (dist <= PersonRadius) return true;
        if (dist > reach + PersonRadius) return false;
        float cos = Math.Clamp(Vector3.Dot(v, axis) / dist, -1f, 1f);
        return MathF.Acos(cos) - MathF.Asin(Math.Min(1f, PersonRadius / dist)) <= outerRadians;
    }
}
