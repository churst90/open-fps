using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Geometry;
using OpenFPS.Sound;
using OpenFPS.Physics;
using OpenFPS.Models;

namespace OpenFPS.Client.Core;

/// <summary>
/// One thing seen through the scope: what it is, where it is against the crosshair, and how it is
/// moving. <see cref="Right"/> and <see cref="Up"/> are radians from the crosshair to its aim point
/// (a person's chest, a vehicle's middle); <see cref="Feet"/> is where it stands.
/// </summary>
public readonly record struct Sighting(
    int Id, SightKind Kind, string Name, Vector3 Feet, Vector3 AimPoint, Vector3 Velocity,
    float Distance, float Right, float Up, bool OnCrosshair, float HalfWidth);

/// <summary>
/// What is in the scope's view: inside its round field at its power, within the range things can be
/// made out at, and not hidden behind anything solid (glass is seen through). Something in the way
/// within the target's own depth is its own outline (a car's panels) and does not hide it.
/// </summary>
public static class ScopeView
{
    /// <summary>A person's chest above their feet: where the crosshair is put on somebody.</summary>
    public const float ChestHeight = 1.2f;

    /// <summary>What an entity is, to a scope, or null for anything it does not pick out
    /// (<see cref="SightKinds.Classify"/>: one policy, the view's bodies' to answer).</summary>
    public static SightKind? Classify(in EntitySnapshot e)
        => SightKinds.Classify(EntityAcoustics.BodyOf(e));

    private static bool IsBody(SightKind k) => k is SightKind.Person or SightKind.Player;

    /// <summary>The words for what something is: "person", a player's name, a vehicle's name
    /// (<see cref="SightKinds.NameOf"/>).</summary>
    public static string NameOf(in EntitySnapshot e, SightKind kind)
        => SightKinds.NameOf(EntityAcoustics.BodyOf(e), kind);

    /// <summary>
    /// Everything in view, left to right. <paramref name="eye"/> and the yaw and pitch are the
    /// crosshair's (with the sway in them).
    /// </summary>
    public static List<Sighting> InView(WorldSnapshot snap, SpatialService spatial, int ownId, Vector3 eye,
                                        float yaw, float pitch, float fovDegrees, float maxRange)
    {
        var seen = new List<Sighting>();
        Vector3 forward = ScopeMath.Forward(yaw, pitch);
        foreach (var e in snap.DynamicEntities)
        {
            if (e.Id == ownId) continue;
            if (Classify(e) is not { } kind) continue;
            bool body = IsBody(kind);
            Vector3 size = e.Definition.Collider.Size;
            Vector3 aim = body ? e.Transform.Position + new Vector3(0f, ChestHeight, 0f) : e.Transform.Position;
            var (r, u, ahead) = ScopeMath.Offset(eye, yaw, pitch, aim);
            if (!ScopeMath.InView(r, u, ahead, fovDegrees)) continue;
            float distance = Vector3.Distance(eye, aim);
            if (distance > maxRange) continue;

            float depth = body ? 0.4f : 0.5f * MathF.Max(size.X, MathF.Max(size.Y, size.Z)) + 1f;
            Vector3 to = aim - eye;
            int targetId = e.Id;
            if (spatial.CastSight(snap, eye, to, distance, out _, out float blocked, skip: s => s.Id == targetId)
                && blocked < distance - depth) continue;

            bool onCrosshair;
            float halfWidth;
            if (body)
            {
                onCrosshair = GeometryUtils.RayIntersectsCylinder(eye, forward, e.Transform.Position + new Vector3(0f, 0.9f, 0f),
                                                                  ExternalBallistics.BodyRadius, ExternalBallistics.BodyHeight, out _);
                halfWidth = MathF.Atan2(ExternalBallistics.BodyRadius, MathF.Max(0.5f, distance));
            }
            else
            {
                Vector3 box = size.X > 0.5f ? size : new Vector3(2f, 1.5f, 4.5f);
                onCrosshair = GeometryUtils.RayIntersectsOBB(eye, forward, e.Transform.Position, box, e.Transform.Rotation, out _);
                halfWidth = MathF.Atan2(0.5f * MathF.Min(box.X, box.Z), MathF.Max(0.5f, distance));
            }
            seen.Add(new Sighting(e.Id, kind, NameOf(e, kind), e.Transform.Position, aim, e.Velocity,
                                  distance, r, u, onCrosshair, halfWidth));
        }
        seen.Sort(static (a, b) => (a.Right, a.Id).CompareTo((b.Right, b.Id)));
        return seen;
    }

    /// <summary>The nearest thing the crosshair is on, if any.</summary>
    public static Sighting? OnCrosshair(IReadOnlyList<Sighting> seen)
    {
        Sighting? best = null;
        foreach (var s in seen)
            if (s.OnCrosshair && (best == null || s.Distance < best.Value.Distance)) best = s;
        return best;
    }

    /// <summary>"person, 340 metres, a little left and above, walking right".</summary>
    public static string TargetLine(in Sighting s, float fovDegrees, Vector3 lookForward,
                                    UnitSystem units = UnitSystem.Metric)
        => $"{s.Name}, {ScopeWords.DistanceWords(s.Distance, units)}, "
         + $"{ScopeMath.RelativeWords(s.Right, s.Up, fovDegrees, s.HalfWidth)}, "
         + ScopeWords.MovementWords(s.Velocity, lookForward, !IsBody(s.Kind), units);

    /// <summary>How far the rangefinder reads, and how far the crosshair's surface is looked for.</summary>
    public const float RangefinderMetres = 2000f;

    /// <summary>
    /// Numpad 5: what is under the crosshair. Somebody or something on it first ("person, 340
    /// metres, on a roof 9 metres up, walking left"), else the surface it rests on ("Elm Street roof,
    /// concrete, 230 metres"), else "Nothing within 2000 metres".
    /// </summary>
    public static string Describe(WorldSnapshot snap, SpatialService spatial, IReadOnlyList<Sighting> seen,
                                  Vector3 eye, Vector3 forward, float ownFeetY,
                                  UnitSystem units = UnitSystem.Metric)
    {
        bool surface = spatial.CastSight(snap, eye, forward, RangefinderMetres, out var hit, out float d, glassBlocks: true);
        if (OnCrosshair(seen) is { } s && (!surface || s.Distance <= d + 1f))
        {
            bool body = IsBody(s.Kind);
            float feetY = body ? s.Feet.Y : s.Feet.Y - 0.5f * MathF.Max(1f, snap.Entities.TryGetValue(s.Id, out var v) ? v.Definition.Collider.Size.Y : 1.5f);
            bool roof = body && StandsOnRoof(snap, spatial, s.Feet);
            return $"{s.Name}, {ScopeWords.DistanceWords(s.Distance, units)}, {ScopeWords.HeightWords(feetY - ownFeetY, roof, units)}, "
                 + $"{ScopeWords.MovementWords(s.Velocity, forward, !body, units)}.";
        }
        if (surface)
        {
            string name = hit.Definition.Identity.Name;
            if (string.IsNullOrWhiteSpace(name)) name = "something";
            string material = hit.Definition.Material.Material;
            string made = string.IsNullOrEmpty(material) || material == "Generic" ? "" : $", {material.ToLowerInvariant()}";
            return $"{name}{made}, {ScopeWords.DistanceWords(d, units)}.";
        }
        return $"Nothing within {UnitWords.Distance(RangefinderMetres, units)}.";
    }

    /// <summary>Numpad period: the exact distance to what the crosshair is on, to the metre.</summary>
    public static string Range(WorldSnapshot snap, SpatialService spatial, IReadOnlyList<Sighting> seen, Vector3 eye, Vector3 forward,
                               UnitSystem units = UnitSystem.Metric)
    {
        bool surface = spatial.CastSight(snap, eye, forward, RangefinderMetres, out _, out float d, glassBlocks: true);
        float? reading = surface ? d : null;
        if (OnCrosshair(seen) is { } s && (reading == null || s.Distance < reading)) reading = s.Distance;
        return reading is { } m ? $"{ScopeWords.RangeWords(m, units)}." : "No reading.";
    }

    /// <summary>How far under the surface somebody stands on a room's air is looked for, metres: a slab, its ceiling
    /// void and a plenum.</summary>
    public const float RoomAirDepthMetres = 3f;

    /// <summary>How far under a top a floor it shelters is looked for, metres: a petrol station canopy's or a road
    /// bridge's clearance, about 4.5 (a lorry is 4.1 high and needs to pass under either).</summary>
    public const float ShelterDropMetres = 4.5f;

    /// <summary>How far up nothing must be for somebody to be under the open sky, metres: higher than any building.</summary>
    public const float OpenSkyMetres = 1000f;

    /// <summary>
    /// Whether somebody standing at <paramref name="feet"/> is on a roof: what they stand on is a roof's own shape (a
    /// pitched roof from the shape library), or they are under the open sky, in no room, with a room's air or a floor
    /// a person could stand on under it (a bus shelter, a porch roof, a carport, a petrol station canopy). Not its
    /// name: "Marlow Tower stairs, floor 7 to the roof" is a landing indoors, and a roof the generator does not call
    /// one is still a roof.
    /// </summary>
    public static bool StandsOnRoof(WorldSnapshot snap, SpatialService spatial, Vector3 feet)
    {
        var from = feet + new Vector3(0f, 0.3f, 0f);
        if (!spatial.CastSight(snap, from, -Vector3.UnitY, 1.5f, out var under, out float d, glassBlocks: true)) return false;
        if (spatial.SurfaceFlagsAlong(snap, from, -Vector3.UnitY, 1.5f).HasFlag(OpenFPS.Geometry.SurfaceFlags.Roof)) return true;
        // Under the open sky and in no room: on a suspended ceiling, under the roof, is not on the roof.
        if (Indoors(snap, spatial, feet + new Vector3(0f, 1f, 0f))) return false;
        if (!spatial.UnderOpenSky(snap, feet + new Vector3(0f, 0.1f, 0f), OpenSkyMetres)) return false;
        var top = from - new Vector3(0f, d, 0f);
        for (float depth = 0.25f; depth <= RoomAirDepthMetres; depth += 0.25f)
            if (Indoors(snap, spatial, top - new Vector3(0f, depth, 0f))) return true;
        // A canopy is shelter, not an enclosure: the air under its underside has standing headroom, and a floor is
        // below. The underside is the bottom of what stands under the feet, not their surface, so a thick slab's
        // own depth is not counted as headroom.
        if (!snap.Entities.TryGetValue(under.Id, out var body)) return false;
        float underside = top.Y;
        if (body.Definition.Collider.Size.Y > 0f)
            underside = body.Transform.Position.Y - 0.5f * body.Definition.Collider.Size.Y;
        var column = new Vector3(top.X, 0f, top.Z);
        const float Margin = 0.05f;
        // The highest floor under the top is the first thing below it; it leaves standing headroom, and lies within
        // the deepest shelter (no floor answers far below every map).
        float floor = PhysicsUtils.GetGroundHeight(snap, column with { Y = underside - Margin }, under.Id, out _);
        if (floor >= underside - BodyConstants.PersonHeight) return false;
        return floor >= underside - ShelterDropMetres;
    }

    /// <summary>Whether a point is in a room (a region declared indoors).</summary>
    private static bool Indoors(WorldSnapshot snap, SpatialService spatial, Vector3 at)
    {
        int region = spatial.GetRegionAt(snap, at);
        return region != OpenFPS.Acoustics.AcousticConstants.GlobalRegionId
               && snap.Entities.TryGetValue(region, out var r) && r.Definition.Region.IsIndoor;
    }
}

/// <summary>What the guidance tone should do: be silent, pulse at a closeness, or hold its note.</summary>
public readonly record struct Guidance(bool Sounding, bool OnTarget, float Closeness)
{
    public static readonly Guidance Silent = new(false, false, 0f);

    /// <summary>
    /// Silent with nothing in view, the held note with the crosshair on anything it picks out, else
    /// pulses at how near the crosshair is to the nearest thing, on a log scale from the edge of the
    /// view (0) to touching it (1). Drop, wind and lead are the shooter's.
    /// </summary>
    public static Guidance For(IReadOnlyList<Sighting> seen, float fovDegrees)
    {
        if (seen.Count == 0) return Silent;
        if (seen.Any(s => s.OnCrosshair)) return new Guidance(true, true, 1f);
        float half = 0.5f * fovDegrees * MathF.PI / 180f;
        float best = float.MaxValue, edge = 0f;
        foreach (var s in seen)
        {
            float a = MathF.Sqrt(s.Right * s.Right + s.Up * s.Up);
            if (a < best) { best = a; edge = s.HalfWidth; }
        }
        float on = MathF.Max(1e-5f, edge);
        float c = 1f - Math.Clamp(MathF.Log(MathF.Max(best, on) / on) / MathF.Log(MathF.Max(half, on * 1.01f) / on), 0f, 1f);
        return new Guidance(true, false, c);
    }
}

/// <summary>
/// The scope's words in the player's units. <see cref="ScopeMath"/> keeps the shared arithmetic and the
/// metric words the tests have always read, and stays untouched: it is in OpenFPS.Common, whose sources
/// are the wire hash. This layer keeps the same rounding and asks <see cref="UnitWords"/> for the words.
/// </summary>
internal static class ScopeWords
{
    /// <summary>A distance as a person would say it: to the metre close in, to five metres out to two
    /// hundred, to ten beyond.</summary>
    public static string DistanceWords(float metres, UnitSystem units)
    {
        if (metres < 1.5f) return UnitWords.Distance(1f, units);
        int rounded = metres < 50f ? (int)MathF.Round(metres)
                    : metres < 200f ? 5 * (int)MathF.Round(metres / 5f)
                    : 10 * (int)MathF.Round(metres / 10f);
        return UnitWords.Distance(rounded, units);
    }

    /// <summary>The rangefinder's reading: to the metre, as a laser reads.</summary>
    public static string RangeWords(float metres, UnitSystem units)
        => UnitWords.Distance((int)MathF.Round(metres), units);

    /// <summary>"2 metres below", "on a roof 9 metres up", "level with you".</summary>
    public static string HeightWords(float metresAboveYou, bool onRoof, UnitSystem units)
    {
        int n = (int)MathF.Round(MathF.Abs(metresAboveYou));
        string roof = onRoof ? "on a roof " : "";
        if (n < 1) return onRoof ? "on a roof level with you" : "level with you";
        string metres = UnitWords.Distance(n, units);
        return metresAboveYou > 0f ? $"{roof}{metres} up" : $"{roof}{metres} below";
    }

    /// <summary>How something is moving, seen from where you are looking: across the view or along it,
    /// whichever is more of the movement, and a vehicle's speed in the player's units.</summary>
    public static string MovementWords(Vector3 velocity, Vector3 lookForward, bool isVehicle, UnitSystem units)
    {
        Vector3 flat = new(velocity.X, 0f, velocity.Z);
        float speed = flat.Length();
        if (speed < (isVehicle ? 0.5f : 0.3f)) return isVehicle ? "stopped" : "standing still";
        Vector3 f = Vector3.Normalize(new Vector3(lookForward.X, 0f, lookForward.Z) + new Vector3(0f, 0f, 1e-6f));
        Vector3 right = new(f.Z, 0f, -f.X);
        float across = Vector3.Dot(flat, right), along = Vector3.Dot(flat, f);
        string way = MathF.Abs(across) >= MathF.Abs(along)
            ? (across > 0f ? "right" : "left")
            : (along > 0f ? "away" : "towards you");
        if (isVehicle) return $"driving {way} at {UnitWords.Speed(speed, units)}";
        return $"{(speed > 2.6f ? "running" : "walking")} {way}";
    }

    /// <summary>"zeroed for 400 metres", or past what the round can be zeroed for.</summary>
    public static string ZeroWords(float? metres, UnitSystem units)
        => metres is { } m ? $"zeroed for {UnitWords.Distance(5 * (int)MathF.Round(m / 5f), units)}" : "beyond where it can be zeroed";
}

/// <summary>
/// The scope in the player's hands: up or down, its power, its turret, the sway, and which target was
/// last read out. Everything it says is returned as a sentence for the session to speak.
/// </summary>
public sealed class ScopeController
{
    public const string NumLockWarning = "Num Lock is off. The scope keys need it on.";

    public bool Raised { get; private set; }
    public ScopeDefinition? Scope { get; private set; }
    public WeaponDefinition? Weapon { get; private set; }
    private int _power;
    private int _clicks;

    /// <summary>The guidance tone, on unless turned off. Kept when the scope is lowered.</summary>
    public bool ToneOn { get; set; } = true;

    /// <summary>The player's units for the scope's words: Metric in code, as the aids' default, and set
    /// from NavigationAids.Units by the session.</summary>
    public UnitSystem Units { get; set; } = UnitSystem.Metric;

    public ScopeSway Sway { get; } = new();
    /// <summary>The sway now, radians right and up.</summary>
    public (float Right, float Up) SwayNow { get; set; }

    /// <summary>The target read out last by 7 or 9, so the next press goes on from it.</summary>
    public int CurrentTargetId { get; private set; } = -1;

    public float Magnification => Scope?.Magnifications[_power] ?? 1f;
    public float FieldOfViewDegrees => Scope?.FieldOfViewDegrees(Magnification) ?? 60f;
    public int Clicks => _clicks;
    public float ElevationMil => Scope == null ? 0f : _clicks * Scope.ClickMil;

    /// <summary>Why the scope cannot come up, or null when it can.</summary>
    public static string? CannotRaise(string heldWeaponId, string heldScopeId, bool riding)
    {
        if (riding) return "Not from a seat.";
        if (string.IsNullOrEmpty(heldWeaponId)) return "You are not holding a rifle.";
        if (string.IsNullOrEmpty(heldScopeId) || !ScopeRegistry.TryGet(heldScopeId, out _))
            return WeaponRegistry.TryGet(heldWeaponId, out var w) ? $"The {w.DisplayName} has no scope." : "That has no scope.";
        return null;
    }

    /// <summary>Puts the scope to the eye. Says the power and the zero, and that Num Lock is off when it is.</summary>
    public string Raise(string weaponId, string scopeId, bool? numLockOn)
    {
        ScopeRegistry.TryGet(scopeId, out var scope);
        WeaponRegistry.TryGet(weaponId, out var weapon);
        if (Scope != scope || Weapon != weapon) { _power = 0; _clicks = 0; }
        Scope = scope;
        Weapon = weapon;
        Raised = true;
        Sway.Reset();
        CurrentTargetId = -1;
        string line = $"Scope up, {PowerWords()}, {ZeroWords()}.";
        return numLockOn == false ? $"{line} {NumLockWarning}" : line;
    }

    public string Lower()
    {
        Raised = false;
        Sway.Reset();
        SwayNow = (0f, 0f);
        return "Scope down.";
    }

    /// <summary>Lowers it without a word: the gun left the hands, or the player sat down.</summary>
    public void Drop() { Raised = false; Sway.Reset(); SwayNow = (0f, 0f); }

    private string PowerWords() => $"{Magnification:0.#} power";

    /// <summary>One stop of the zoom ring in or out.</summary>
    public string Zoom(int direction)
    {
        if (Scope == null) return "No scope.";
        int next = Math.Clamp(_power + Math.Sign(direction), 0, Scope.Magnifications.Length - 1);
        if (next == _power) return direction > 0 ? $"{PowerWords()}, the most it goes." : $"{PowerWords()}, the least it goes.";
        _power = next;
        return $"{PowerWords()}.";
    }

    /// <summary>The nearest stop to a power typed, "/zoom 12".</summary>
    public string ZoomTo(float power)
    {
        if (Scope == null) return "No scope.";
        int best = 0;
        for (int i = 1; i < Scope.Magnifications.Length; i++)
            if (MathF.Abs(Scope.Magnifications[i] - power) < MathF.Abs(Scope.Magnifications[best] - power)) best = i;
        _power = best;
        return $"{PowerWords()}.";
    }

    /// <summary>The turret's clicks the most it goes up.</summary>
    public int MaxClicks => Scope == null ? 0 : (int)MathF.Round(Scope.MaxElevationMil / Scope.ClickMil);

    /// <summary>One click of the elevation turret up (+1) or down (-1), said as the distance it is now
    /// zeroed for.</summary>
    public string Click(int direction)
    {
        if (Scope == null) return "No scope.";
        int next = Math.Clamp(_clicks + Math.Sign(direction), 0, MaxClicks);
        if (next == _clicks) return direction > 0 ? $"The turret is all the way up, {ZeroWords()}." : $"The turret is at its zero, {ZeroWords()}.";
        _clicks = next;
        return ZeroWords();
    }

    /// <summary>The turret set for a distance: the nearest click to the come-up it needs.</summary>
    public string ZeroFor(float metres)
    {
        if (Scope == null || Weapon == null) return "No scope.";
        float mil = ExternalBallistics.ComeUpMil(Weapon.Projectile, MathF.Max(Scope.BaseZeroMetres, metres), Scope.BaseZeroMetres, Scope.SightHeightMetres);
        _clicks = Math.Clamp((int)MathF.Round(mil / Scope.ClickMil), 0, MaxClicks);
        return $"{Capital(ZeroWords())}, {_clicks} {(_clicks == 1 ? "click" : "clicks")} up.";
    }

    /// <summary>The distance the turret is zeroed for now.</summary>
    public float? ZeroMetres
    {
        get
        {
            if (Scope == null || Weapon == null) return null;
            if (_clicks == 0) return Scope.BaseZeroMetres;
            float angle = ExternalBallistics.ZeroAngle(Weapon.Projectile, Scope.BaseZeroMetres, Scope.SightHeightMetres) + ElevationMil / 1000f;
            return ExternalBallistics.ZeroDistanceFor(Weapon.Projectile, angle, Scope.SightHeightMetres);
        }
    }

    public string ZeroWords() => ScopeWords.ZeroWords(ZeroMetres, Units);

    /// <summary>
    /// The next (+1) or previous (-1) thing in view, left to right, from the one read last. The aim
    /// does not move; this only says where things are.
    /// </summary>
    public string NextTarget(IReadOnlyList<Sighting> seen, int direction, Vector3 lookForward)
    {
        if (seen.Count == 0) { CurrentTargetId = -1; return "Nobody in view."; }
        int at = -1;
        for (int i = 0; i < seen.Count; i++) if (seen[i].Id == CurrentTargetId) at = i;
        int next = at < 0 ? (direction > 0 ? 0 : seen.Count - 1) : ((at + Math.Sign(direction)) % seen.Count + seen.Count) % seen.Count;
        var s = seen[next];
        CurrentTargetId = s.Id;
        string count = seen.Count == 1 ? "" : $" {next + 1} of {seen.Count}.";
        return ScopeView.TargetLine(s, FieldOfViewDegrees, lookForward, Units) + "." + count;
    }

    private static string Capital(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
}
