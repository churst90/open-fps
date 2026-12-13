using System.Numerics;
using System.Text.Json;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Audio.Data;
using OpenFPS.Common;
using OpenFPS.Models;
using Serilog;
using OpenFPS.Sound;
using OpenFPS.Sound.Core;

namespace OpenFPS.Client.Core;

/// <summary>
/// The beacons a listener hears: a short blip from each of the nearest doors, things to pick up,
/// vehicles, stairs and other players, in whichever categories are on (<see cref="Beacons"/> decides).
/// A blip is a sound in the world at the thing, so direction and distance are heard, not described.
/// Only the nearest few of each kind, each on its own staggered beat, so a corridor of doors is not a
/// wall of beeping. Authored beacons (prefabs of Type Beacon) are ordinary emitters, but obey the same
/// <see cref="IsOn"/>.
/// </summary>
public sealed class BeaconAids
{
    private readonly AudioEngineFacade _audio;
    private readonly BeaconPreferences _prefs;
    private readonly OpenFPS.Audio.Acoustics.SpatialAcoustics? _acoustics;
    private Dictionary<string, Beacons.Policy> _policy = Beacons.ReadPolicies(null);

    /// <summary>How many blips have been made: each its own voice.</summary>
    private int _idx;
    private bool _registered;
    private readonly Dictionary<int, double> _next = new();

    /// <summary>What each category the client blips for itself sounds like, how far it reaches, and
    /// how many of it are heard at once.</summary>
    private static readonly Dictionary<string, (string Sound, float Hz, float Range, int Nearest)> Kinds = new()
    {
        [Beacons.Door] = ("SYNTH/beacon_door_chime", 523f, 12f, 3),
        [Beacons.Item] = ("SYNTH/beacon_item_ring", 1046f, 10f, 3),
        [Beacons.Nature] = ("SYNTH/beacon_item_ring", 1046f, 10f, 3),
        [Beacons.Vehicle] = ("SYNTH/beacon_vehicle_hum", 262f, 25f, 2),
        // One a floor, and only your floor's (StairCues.FloorBeacons): the levels in between need one
        // too (Cody, 2026-10-04), and every flight end on every floor filled the shaft with blips.
        // 15 m: on the city's towers a floor's way up is up to 11.7 m from the stairwell door, and
        // at 10 m it was silent from there.
        [Beacons.Stairs] = ("SYNTH/beacon_stairs_steps", 392f, 15f, 2),
        [Beacons.Player] = ("SYNTH/beacon_player_call", 392f, 30f, 4),
    };

    /// <summary>A player in your own team: the player's call on another instrument. See <see cref="TeammateTone"/>.</summary>
    internal const string TeammateSound = "SYNTH/beacon_player_team";

    /// <summary>How often one beacon sounds unless the player says otherwise, seconds.</summary>
    public const double DefaultEvery = 1.6;
    /// <summary>The range the player may set it in, seconds.</summary>
    public const double MinEvery = 0.5, MaxEvery = 10.0;

    /// <summary>A blip at one metre, dB: a doorbell's worth, well under speech and footsteps' echo.</summary>
    private const float BlipDb = 66f;
    /// <summary>The player's own lift on every beacon, dB: 4 up from the start (Cody, 2026-10-02: louder),
    /// 2 a step with /beacons louder and quieter.</summary>
    public const float DefaultLevelDb = 4f, LevelStepDb = 2f, MinLevelDb = -12f, MaxLevelDb = 18f;
    /// <summary>Where a door's beacon hangs: on the face toward you, at face height above its threshold.</summary>
    private const float FaceHeightMetres = 1.6f;

    /// <summary>Where every blip is given its id and declared as it starts: ClientAudioSystem's registry, or
    /// one of its own on its own.</summary>
    public VoiceRegistry Voices { get; set; }

    public BeaconAids(AudioEngineFacade audio, BeaconPreferences? prefs = null,
                      OpenFPS.Audio.Acoustics.SpatialAcoustics? acoustics = null)
    {
        _audio = audio;
        Voices = new VoiceRegistry { Mixer = audio };
        _prefs = prefs ?? BeaconPreferences.Load();
        _acoustics = acoustics;
        // Made now, off the thread that places sounds: on its first pass it cost that pass about 10 ms.
        // Left on the .NET pool: this package may not reach the work pool (its layer), and the wait is on the first update.
        _tones = System.Threading.Tasks.Task.Run(MakeTones);
    }

    private readonly System.Threading.Tasks.Task<List<(string Sound, float[] Pcm)>> _tones;

    /// <summary>Every beacon's notes, one buffer per sound.</summary>
    private static List<(string Sound, float[] Pcm)> MakeTones()
    {
        int rate = TransientSynth.SampleRate;
        var tones = new List<(string, float[])>();
        var made = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (category, kind) in Kinds)
        {
            // Nature shares the item's ring: the boundary says no new sound is the catalogue's to make.
            if (made.Add(kind.Sound)) tones.Add((kind.Sound, Tone(category, rate)));
        }
        tones.Add((TeammateSound, TeammateTone(rate)));
        return tones;
    }

    /// <summary>
    /// How blocked a beacon you cannot see (<see cref="InSight"/>) may be and still blip: round a near
    /// corner, not through a wall. Through the brick a corridor sounded like one room full of doors
    /// (Cody: "I hear other beacons through walls"). It is not asked of a beacon in sight: a door's own
    /// jamb reads 0.4 to 0.6 from a few metres to one side, and on this figure alone 162 of the city's
    /// 470 doors fell silent (Cody: "I don't hear the beacons for doors now").
    /// </summary>
    private const float MaxOcclusion = 0.5f;

    /// <summary>The map's policies, from its manifest.</summary>
    public void SetMapPolicy(IEnumerable<string>? entries) => _policy = Beacons.ReadPolicies(entries);

    public Beacons.Policy PolicyFor(string category)
        => _policy.TryGetValue(category, out var p) ? p : Beacons.Unset;

    /// <summary>Whether a category is heard right now.</summary>
    public bool IsOn(string? category)
        => string.IsNullOrEmpty(category) || Beacons.IsOn(PolicyFor(category), _prefs.Choice(category));

    /// <summary>Blips whatever is due. <paramref name="selfId"/> is the listener's own body: a player on
    /// the wire like any other, which must never blip at its own ears, and whose team decides who is a
    /// teammate.</summary>
    public void Update(IAcousticWorld world, Vector3 listener, double now, int selfId = -1)
    {
        EnsureSounds();
        if (!_registered) return;
        string myTeam = TeamOf(world, selfId);
        // One look round for every category, at the widest reach of those heard: one per category copied
        // the whole neighbourhood several times a frame.
        float reach = 0f;
        foreach (var (category, kind) in Kinds) if (IsOn(category)) reach = MathF.Max(reach, kind.Range);
        if (reach <= 0f) return;
        _near.Clear();
        world.Near(listener, reach, staticOnly: false, _near);
        _markers.Clear();
        world.Markers(_markers);
        foreach (var (category, kind) in Kinds)
        {
            if (!IsOn(category)) continue;
            bool people = category == Beacons.Player;
            foreach (var (id, feet) in Nearest(world, listener, category, kind.Range, kind.Nearest, skip: selfId))
            {
                // A body's position is its feet; a person is heard from their head, as their breath is.
                var at = people ? feet + new Vector3(0f, Speech.MouthHeight, 0f) : feet;
                if (!_next.TryGetValue(id, out double due))
                {
                    // First heard: start on a beat of its own, so two doors side by side do not blip
                    // in unison for ever.
                    _next[id] = now + (Math.Abs(id) % 16) / 16.0 * _prefs.Every;
                    Ask(world, id, BlipPoint(world, id, at, listener, out _), listener);
                    continue;
                }
                // Asked every frame it is near, so the worker's answer is fresh when it blips.
                if (now < due) { Ask(world, id, BlipPoint(world, id, at, listener, out _), listener); continue; }
                _next[id] = now + _prefs.Every;
                Blip(world, id, people ? SoundFor(world, id, myTeam) : kind.Sound, at, listener);
            }
        }
    }

    /// <summary>
    /// One blip from a thing picked out with comma or period (<see cref="MapTracker"/>), so the ear
    /// finds what the words described. Played even with that category off, since you asked, but not
    /// where the map forbids it; a place has no sound; and like every blip it is not heard through a wall.
    /// False when it was not heard because a wall is in the way, so the tracker can say so: Cody, 2026-10-10, in a
    /// barn, was told of the house's front door "right in front, 18 metres" and heard nothing.
    /// </summary>
    public bool Ping(IAcousticWorld world, int id, TrackCategory category, Vector3 listener, int selfId = -1)
    {
        string? kind = category switch
        {
            TrackCategory.Doors or TrackCategory.Entrances => Beacons.Door,
            TrackCategory.Stairs => Beacons.Stairs,
            TrackCategory.Items => Beacons.Item,
            TrackCategory.Nature => Beacons.Nature,
            TrackCategory.People => Beacons.Player,
            TrackCategory.Vehicles => Beacons.Vehicle,
            _ => null,
        };
        if (kind == null || PolicyFor(kind) == Beacons.Policy.Forbidden) return true;
        if (!world.TryGetBody(id, out var e)) return true;
        EnsureSounds();
        if (!_registered) return true;
        var at = e.Position;
        string sound = Kinds[kind].Sound;
        if (kind == Beacons.Player)
        {
            at += new Vector3(0f, Speech.MouthHeight, 0f);
            sound = SoundFor(world, id, TeamOf(world, selfId));
        }
        return Blip(world, id, sound, at, listener);
    }

    /// <summary>
    /// The soft tick that marks the body from an audio camera apart from it (docs/OPEN_WORLD.md 7.1): the
    /// player beacon's own tone, from the body's head and heard from <paramref name="listener"/> by
    /// the path between, so a wall is heard as one. Not where the map forbids player beacons. False when a wall keeps
    /// it from the camera.
    /// </summary>
    public bool PingSelf(IAcousticWorld world, int id, Vector3 feet, Vector3 listener)
    {
        if (PolicyFor(Beacons.Player) == Beacons.Policy.Forbidden) return true;
        EnsureSounds();
        if (!_registered) return true;
        return Blip(world, id, Kinds[Beacons.Player].Sound, feet + new Vector3(0f, Speech.MouthHeight, 0f), listener);
    }

    /// <summary>
    /// Where a beacon's blip sounds from, and the room it rings: a door's at face height on your side of it,
    /// ringing the room you are in (from the middle of the doorway it rang whichever zone the doorway fell to);
    /// a vehicle's on the side of its body toward you (from the middle of its footprint every path out read 0.95
    /// blocked and none was heard, Cody, 2026-10-05); anything else where it is.
    /// </summary>
    private Vector3 BlipPoint(IAcousticWorld world, int sourceId, Vector3 at, Vector3 listener, out int region)
    {
        region = -1;
        if (TryDoorFace(world, sourceId, listener, out var face, out var inRoom))
        {
            if (_acoustics != null) region = _acoustics.GetRegionAt(world, inRoom);
            return face;
        }
        return TryVehicleSide(world, sourceId, listener, out var side) ? side : at;
    }

    /// <summary>One blip, unless a wall is in the way of it: then false.</summary>
    private bool Blip(IAcousticWorld world, int sourceId, string sound, Vector3 at, Vector3 listener)
    {
        var (gain, reference) = _audio.Hearing.Place(BlipDb + (float)_prefs.LevelDb);
        at = BlipPoint(world, sourceId, at, listener, out int region);
        // The path the worker answers for this beacon (the hand-rolled tracer until it has); the door's own
        // leaf does not block its own blip.
        Ask(world, sourceId, at, listener);
        if (!Reaches(world, sourceId, listener, at, out var path)) return false;
        int blip = _idx++;
        int voiceId = Voices.IdFor(VoiceKind.Beacon, VoiceRegistry.NoEntity, blip);
        Voices.DeclareEvent(voiceId, sourceId, VoiceKind.Beacon, at, BlipDb + (float)_prefs.LevelDb);
        Voices.Submit(new SpatialEmitter
        {
            EntityId = voiceId,
            Seed = VoiceRegistry.SeedOf(VoiceKind.Beacon, VoiceRegistry.NoEntity, blip),
            SoundId = sound,
            Mode = OpenFPS.Sound.PlaybackMode.Single,
            Position = at,
            ApparentPosition = path?.ApparentPosition ?? at,
            EffectiveDistance = path?.EffectiveDistance ?? Vector3.Distance(listener, at),
            Occlusion = path?.Occlusion ?? 0f,
            EqLow = path?.EqLow ?? 1f, EqMid = path?.EqMid ?? 1f, EqHigh = path?.EqHigh ?? 1f,
            AirLowDb = path?.AirLowDb ?? 0f, AirMidDb = path?.AirMidDb ?? 0f, AirHighDb = path?.AirHighDb ?? 0f,
            ApertureFactor = path?.ApertureFactor ?? 1f,
            TransmissionBleed = path?.TransmissionBleed ?? 0f,
            TargetRegionId = region != -1 ? region : path?.RegionId ?? -1,
            Volume = gain,
            EarLevelDb = BlipDb + (float)_prefs.LevelDb,
            MinDistance = reference,
            // As far as a blip of its level is heard (S24): which beacons blip is each kind's own reach.
            Range = _audio.Hearing.AudibleRange(BlipDb + (float)_prefs.LevelDb),
            IsEvent = true,
            Type = EmitterType.WorldLocked,
        });
        return true;
    }

    /// <summary>
    /// Whether a blip from this beacon reaches you, and by what path: the acoustic worker's answer for it, the
    /// path every sustained voice is heard by (the simulator's transmission, the routes through doorways, the
    /// way round one thing that runs on through another, the edge it bends over), or the hand-rolled tracer's
    /// until the worker has answered. A beacon you can see always does; one you cannot must be no more than
    /// half blocked by that path, round a near corner or through a doorway and not through a wall. Whether it
    /// sounds, where from and how loud are the one answer, and so is the tracker's "behind a wall".
    /// </summary>
    internal bool Reaches(IAcousticWorld world, int sourceId, Vector3 listener, Vector3 at,
                          out OpenFPS.Audio.Data.AcousticPathData? path)
    {
        path = Answered(world, sourceId, listener, at);
        return Hears(path, () => InSight(world, sourceId, listener, at));
    }

    /// <summary>The rule on an answer: in sight, or no more than <see cref="MaxOcclusion"/> blocked.</summary>
    internal static bool Hears(OpenFPS.Audio.Data.AcousticPathData? path, Func<bool> inSight)
        => path is not { } blocked || blocked.Occlusion <= MaxOcclusion || inSight();

    /// <summary>The worker's answer for this beacon's blip at <paramref name="at"/> heard at
    /// <paramref name="listener"/>, if it has a fresh one; otherwise the hand-rolled tracer's; null without
    /// acoustics.</summary>
    internal OpenFPS.Audio.Data.AcousticPathData? Answered(IAcousticWorld world, int sourceId, Vector3 listener, Vector3 at)
    {
        if (_acoustics == null) return null;
        float speed = world.TryGetBody(sourceId, out var e) ? e.Velocity.Length() : 0f;
        if (Worker != null && Worker.TryGetDirectFor(ProbeOf(sourceId), at, speed, listener, EarSpeed, out var answer))
        {
            AnsweredByWorker++;
            return answer;
        }
        try { return _acoustics.CalculateAcousticPath(world, sourceId, listener, at); } catch { return null; }
    }

    /// <summary>Where a placed beacon blips from for this listener, and asks the worker about it: for the lab's
    /// count of the doors heard (--beacon-count).</summary>
    internal Vector3 AskFor(IAcousticWorld world, int sourceId, Vector3 listener)
    {
        if (!world.TryGetBody(sourceId, out var body)) return listener;
        var at = BlipPoint(world, sourceId, body.Position, listener, out _);
        Ask(world, sourceId, at, listener);
        return at;
    }

    /// <summary>The acoustic worker blips are heard by (P6); null, the hand-rolled tracer alone.</summary>
    public OpenFPS.Audio.Acoustics.AsyncAcousticWorker? Worker { get; set; }

    /// <summary>How fast the ear moves, m/s: how far from here an answer traced a moment ago may have been
    /// asked (AcousticPathData.Answers).</summary>
    public float EarSpeed { get; set; }

    /// <summary>Blips decided on the worker's answer rather than the tracer's, for a test.</summary>
    internal int AnsweredByWorker { get; private set; }

    /// <summary>The question a beacon's blip is asked of the worker under: a probe of its own, beside the one
    /// its owner's one-offs and voice are asked under.</summary>
    private int ProbeOf(int sourceId) => Voices.IdFor(VoiceKind.Probe, sourceId, VoiceRegistry.BeaconProbe);

    /// <summary>Asks the worker about a beacon's blip from <paramref name="at"/>, its own body left out of the
    /// tracer's rays, so an answer is in by the time it blips.</summary>
    private void Ask(IAcousticWorld world, int sourceId, Vector3 at, Vector3 listener)
    {
        if (Worker == null) return;
        Worker.EnqueueRequest(new OpenFPS.Audio.Acoustics.AcousticRequest
        {
            EntityId = ProbeOf(sourceId), ListenerPos = listener, SourcePos = at,
            SourceRadius = AudioEmission.MinOcclusionRadius, LeaveOut = sourceId,
        });
    }

    /// <summary>
    /// Whether nothing stands between you and the face of the thing on your side of it: one ray from
    /// just off its thinnest face, which clears the jamb and the wall a door is set into.
    /// </summary>
    internal bool InSight(IAcousticWorld world, int sourceId, Vector3 listener, Vector3 at)
    {
        if (_acoustics == null || !world.TryGetBody(sourceId, out var e)) return false;
        // A vehicle's blip is already off its body on your side (TryVehicleSide). Stepped off its
        // narrowest face instead, the ray would cut across its own bonnet.
        if (IsVehicle(e))
        {
            var ray = listener - at;
            float len = ray.Length();
            return len < 0.05f || !_acoustics.RaycastMaterial(world, at, ray / len, len - 0.05f,
                                                                     out _, out _, out _, ignoreEntityId: sourceId);
        }
        var size = e.Size;
        Vector3 axis = size.X <= size.Y && size.X <= size.Z ? Vector3.UnitX
                     : size.Z <= size.Y ? Vector3.UnitZ : Vector3.UnitY;
        float half = axis == Vector3.UnitX ? size.X : axis == Vector3.UnitZ ? size.Z : size.Y;
        var normal = Vector3.Transform(axis, e.Rotation);
        if (Vector3.Dot(listener - at, normal) < 0) normal = -normal;
        var face = at + normal * (0.5f * half + FaceClearance);
        var toEar = listener - face;
        float dist = toEar.Length();
        if (dist < 0.05f) return true;
        return !_acoustics.RaycastMaterial(world, face, toEar / dist, dist - 0.05f,
                                                   out _, out _, out _, ignoreEntityId: sourceId);
    }

    /// <summary>A door's face toward the listener at face height, and a point half a metre into the room
    /// in front of it.</summary>
    internal static bool TryDoorFace(IAcousticWorld world, int sourceId, Vector3 listener, out Vector3 face, out Vector3 inRoom)
    {
        face = inRoom = default;
        if (!world.TryGetBody(sourceId, out var e)
            || !string.Equals(e.Beacon, Beacons.Door, StringComparison.OrdinalIgnoreCase)) return false;
        var size = e.Size;
        if (size.X <= 0f || size.Y <= 0f || size.Z <= 0f) return false;
        Vector3 axis = size.X <= size.Z ? Vector3.UnitX : Vector3.UnitZ;
        float thick = axis == Vector3.UnitX ? size.X : size.Z;
        var normal = Vector3.Transform(axis, e.Rotation);
        normal.Y = 0f;
        if (normal.LengthSquared() < 1e-6f) return false;
        normal = Vector3.Normalize(normal);
        var centre = e.Position;
        if (Vector3.Dot(listener - centre, normal) < 0f) normal = -normal;
        float bottom = centre.Y - size.Y * 0.5f, top = centre.Y + size.Y * 0.5f;
        face = new Vector3(centre.X, MathF.Min(bottom + FaceHeightMetres, top - 0.1f), centre.Z) + normal * (thick * 0.5f + 0.05f);
        inRoom = face + normal * 0.5f;
        return true;
    }

    /// <summary>
    /// Where a vehicle's blip sounds from: the point of its collider box nearest you, a little out from
    /// it, between sills and roof at the height nearest your ears. A line from a box's nearest point
    /// never passes back through the box, so a vehicle never blocks its own beacon. False for anything
    /// not a vehicle beacon, one with no body, and one you are inside.
    /// </summary>
    internal static bool TryVehicleSide(IAcousticWorld world, int sourceId, Vector3 listener, out Vector3 side)
    {
        side = default;
        if (!world.TryGetBody(sourceId, out var e) || !IsVehicle(e)) return false;
        var size = e.Size;
        if (size.X <= 0f || size.Z <= 0f || Inside(e, listener)) return false;
        var rotation = e.Rotation;
        var local = Vector3.Transform(listener - e.Position, Quaternion.Inverse(rotation));
        float hx = size.X * 0.5f + VehicleClearance, hz = size.Z * 0.5f + VehicleClearance;
        float roof = MathF.Max(size.Y, 0.4f);
        float low = MathF.Min(VehicleSillMetres, roof * 0.5f), high = MathF.Max(low, roof - 0.1f);
        var nearest = new Vector3(Math.Clamp(local.X, -hx, hx), Math.Clamp(local.Y, low, high), Math.Clamp(local.Z, -hz, hz));
        side = e.Position + Vector3.Transform(nearest, rotation);
        return true;
    }

    /// <summary>How far out from a vehicle's body its blip hangs, metres: clear of its panels and
    /// mirrors, and still at the vehicle.</summary>
    private const float VehicleClearance = 0.3f;
    /// <summary>The lowest a vehicle's blip sounds above where it rests: about its sills.</summary>
    private const float VehicleSillMetres = 0.5f;

    private static bool IsVehicle(AcousticBody e)
        => string.Equals(e.Beacon, Beacons.Vehicle, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether you are inside a vehicle's body, in plan and below its roof: sitting in it.
    /// A car you are in is not one you are looking for, and does not take a nearer one's place.</summary>
    internal static bool Inside(AcousticBody e, Vector3 listener)
    {
        var size = e.Size;
        var local = Vector3.Transform(listener - e.Position, Quaternion.Inverse(e.Rotation));
        return MathF.Abs(local.X) < size.X * 0.5f && MathF.Abs(local.Z) < size.Z * 0.5f
            && local.Y > -0.5f && local.Y < MathF.Max(size.Y, 0.4f) + 0.5f;
    }

    /// <summary>How far off a face to start the sight line: past the half-thickness of any wall on
    /// the city (brick is 175 mm), so the wall a door is set into is not what the ray hits.</summary>
    private const float FaceClearance = 0.35f;

    /// <summary>The team a body says it is in, or "" for none or no such body.</summary>
    internal static string TeamOf(IAcousticWorld world, int id)
        => id >= 0 && world.TryGetBody(id, out var e) ? e.Team ?? "" : "";

    /// <summary>The teammate's call for a player in your team, the player's otherwise. Two players in no
    /// team are not on the same side.</summary>
    internal static string SoundFor(IAcousticWorld world, int id, string myTeam)
        => myTeam.Length > 0 && string.Equals(TeamOf(world, id), myTeam, StringComparison.OrdinalIgnoreCase)
            ? TeammateSound : Kinds[Beacons.Player].Sound;

    // What Update found round the listener this frame, and Nearest's working list, kept between frames.
    private readonly List<AcousticBody> _near = new(), _markers = new();
    private readonly List<(int Id, Vector3 At, float D)> _found = new();

    /// <summary>The nearest things of a category within reach of what Update found, and where to blip them from.</summary>
    private List<(int Id, Vector3 At)> Nearest(IAcousticWorld world, Vector3 listener, string category, float range, int count,
                                               int skip = -1)
    {
        var found = _found;
        found.Clear();
        var floorBeacons = category == Beacons.Stairs ? FloorBeacons(world) : null;
        void Consider(AcousticBody e)
        {
            if (e.Id == skip) return;
            if (!string.Equals(e.Beacon, category, StringComparison.OrdinalIgnoreCase)) return;
            var at = e.Position;
            float d = Vector3.Distance(listener, at);
            if (d > range) return;
            // Other floors' stair beacons are in sight up an open stairwell and can be nearer than your
            // own floor's, but they are not the way up from here.
            if (floorBeacons != null && (!floorBeacons.Contains(e.Id) || MathF.Abs(at.Y - listener.Y) > StairCues.OtherFloorMetres))
                return;
            if (category == Beacons.Vehicle && Inside(e, listener)) return;
            found.Add((e.Id, at, d));
        }
        // The static grid round the listener, and everything that moves: a door leaf that swings, a
        // car that has been driven. Nor is a marker nothing can bump into, such as the end of a flight of stairs.
        foreach (var e in _near) Consider(e);
        foreach (var e in _markers) Consider(e);
        found.Sort(static (a, b) => (a.D, a.Id).CompareTo((b.D, b.Id)));
        // Kept between calls: each list is walked to its end before the next category asks.
        var result = _nearest;
        result.Clear();
        var seen = _seen;
        seen.Clear();
        foreach (var f in found)
        {
            if (!seen.Add(f.Id)) continue;
            result.Add((f.Id, f.At));
            if (result.Count >= count) break;
        }
        return result;
    }

    private readonly List<(int Id, Vector3 At)> _nearest = new();
    private readonly HashSet<int> _seen = new();

    // The stairs' floor beacons, and the markers they were found from: pairing every marker with every other
    // was 9 ms of every placement pass on the busy street, for an answer that changes only with the markers.
    private HashSet<int>? _floorBeacons;
    private List<(int Id, Vector3 At, Quaternion Rotation, string? Name)> _stairsFrom = new(), _stairsNow = new();

    /// <summary><see cref="StairCues.FloorBeacons"/> for the markers Update found, found again only when one of
    /// the stair markers it reads (where, which way, its name) is not as it was.</summary>
    private HashSet<int> FloorBeacons(IAcousticWorld world)
    {
        _stairsNow.Clear();
        foreach (var m in _markers)
            if (string.Equals(m.Beacon, Beacons.Stairs, StringComparison.OrdinalIgnoreCase))
                _stairsNow.Add((m.Id, m.Position, m.Rotation, m.Name));
        if (_floorBeacons == null || !_stairsNow.SequenceEqual(_stairsFrom))
        {
            _floorBeacons = StairCues.FloorBeacons(world);
            (_stairsFrom, _stairsNow) = (_stairsNow, _stairsFrom);
        }
        return _floorBeacons;
    }

    private void EnsureSounds()
    {
        if (_registered) return;
        int rate = TransientSynth.SampleRate;
        bool ok = true;
        foreach (var (sound, pcm) in _tones.Result)
            ok &= _audio.RegisterSynthesisedSoundFloat(sound, pcm, rate);
        _registered = ok;
    }

    /// <summary>
    /// What each kind of beacon sounds like: soft sine notes told apart by shape as much as pitch (Cody,
    /// 2026-09-29: "unique sine, easy on the ears ... unobtrusive but easily picked out when nearby").
    /// Nothing high and chirpy (a high beep by a doorway was heard as a crossing's chirp), so all sit
    /// between C4 and C6; and nothing clicks: every note rises over a few milliseconds and dies away.
    ///
    ///   door      two notes rising a fourth, C5 then F5 — a soft ding-dong, upward
    ///   vehicle   two low warm pulses on one note, C4 — a hum, twice
    ///   item      one small ring, C6, that dies away — a glass tapped once
    ///   nature    the item's ring again: its own kind, with no new sound made for it
    ///   exit      a rising major chord, C5 E5 G5 — the way out
    ///   stairs    four quick notes climbing by tones, G4 A4 B4 C#5 — steps
    ///   waypoint  one slow swell on A4 — somewhere to go
    ///   player    two notes falling a minor third, G4 then E4 — the interval a voice calls a name on
    ///   teammate  the same call, G4 then E4, on another instrument: hollow and reedy, a triangle's odd
    ///             harmonics and the login chime's octave — the same person-shape, one of yours
    /// </summary>
    internal static float[] Tone(string category, int rate) => category switch
    {
        Beacons.Door => Notes(rate, (523.25f, 0.00f, 0.16f, 1.0f), (698.46f, 0.13f, 0.22f, 0.9f)),
        Beacons.Vehicle => Notes(rate, (261.63f, 0.00f, 0.16f, 1.0f), (261.63f, 0.22f, 0.16f, 0.85f)),
        Beacons.Item => Notes(rate, (1046.5f, 0.00f, 0.35f, 0.8f)),
        Beacons.Exit => Notes(rate, (523.25f, 0.00f, 0.13f, 0.9f), (659.25f, 0.10f, 0.13f, 0.9f), (783.99f, 0.20f, 0.25f, 1.0f)),
        Beacons.Stairs => Notes(rate, (392.00f, 0.00f, 0.09f, 0.8f), (440.00f, 0.08f, 0.09f, 0.85f),
                                      (493.88f, 0.16f, 0.09f, 0.9f), (554.37f, 0.24f, 0.14f, 1.0f)),
        Beacons.Player => Call(rate, 1f),
        _ => Swell(rate, 440f, 0.45f),
    };

    /// <summary>
    /// A player in your team: the player's call on another instrument (Cody, 2026-10-03: "use that same
    /// sound and change the wave form ... told apart if they were side by side"), hollow and a little
    /// reedy from <see cref="TeammateTimbre"/>. Matched to the call's RMS, so a teammate is not louder
    /// than a stranger.
    /// </summary>
    internal static float[] TeammateTone(int rate)
    {
        var mate = Notes(rate, 0.012f, TeammateTimbre, (392.00f, 0.00f, 0.14f, 1.0f), (329.63f, 0.15f, 0.22f, 0.9f));
        var player = Call(rate, 1f);
        double rp = 0, rm = 0;
        foreach (var v in player) rp += v * v;
        foreach (var v in mate) rm += v * v;
        float k = (float)Math.Sqrt(rp / Math.Max(rm, 1e-12));
        // ...but never over the 0.9 peak every beacon is made to: the harmonics line up into higher peaks.
        float peak = 1e-6f;
        foreach (var v in mate) peak = MathF.Max(peak, MathF.Abs(v));
        k = MathF.Min(k, 0.9f / peak);
        for (int i = 0; i < mate.Length; i++) mate[i] *= k;
        return mate;
    }

    /// <summary>The teammate's instrument: (harmonic, amplitude). The octave at the login chime's quarter;
    /// the 3rd, 5th and 7th at a triangle wave's 1/n², alternating in sign as a triangle's do.</summary>
    internal static readonly (float Harmonic, float Amplitude)[] TeammateTimbre =
        { (2f, 0.25f), (3f, -1f / 9f), (5f, 1f / 25f), (7f, -1f / 49f) };

    /// <summary>The other beacons' instrument: the octave above at a tenth.</summary>
    private static readonly (float Harmonic, float Amplitude)[] PlainTimbre = { (2f, 0.1f) };

    /// <summary>
    /// The player's call: G4 falling to E4, the minor third a voice calls a name on, and the only
    /// falling figure in the set. Both notes scaled by <paramref name="ratio"/>, the timing the same.
    /// A 12 ms rise, not the others' 6: a low note that fast reaches most of its height inside 2 ms,
    /// which is a click.
    /// </summary>
    private static float[] Call(int rate, float ratio)
        => Notes(rate, 0.012f, PlainTimbre, (392.00f * ratio, 0.00f, 0.14f, 1.0f), (329.63f * ratio, 0.15f, 0.22f, 0.9f));

    /// <summary>Soft sine notes: (Hz, starts at s, rings for s, level). A 6 ms rise, an exponential
    /// fall over the note, and the octave above at a tenth of the level.</summary>
    private static float[] Notes(int rate, params (float Hz, float At, float Ring, float Level)[] notes)
        => Notes(rate, 0.006f, PlainTimbre, notes);

    /// <summary>The same, with a rise of <paramref name="riseSeconds"/> and the harmonics in <paramref name="timbre"/>.</summary>
    private static float[] Notes(int rate, float riseSeconds, (float Harmonic, float Amplitude)[] timbre,
                                 params (float Hz, float At, float Ring, float Level)[] notes)
    {
        float end = 0f;
        foreach (var n in notes) end = MathF.Max(end, n.At + n.Ring * 1.6f);
        var buf = new float[(int)(end * rate) + 1];
        foreach (var n in notes)
        {
            int a = (int)(n.At * rate), len = (int)(n.Ring * 1.6f * rate);
            for (int i = 0; i < len && a + i < buf.Length; i++)
            {
                float t = i / (float)rate;
                float rise = MathF.Min(1f, t / riseSeconds);
                rise = rise * rise * (3f - 2f * rise);                        // smooth, no click
                float fall = MathF.Exp(-t * 4.6f / n.Ring);                  // -40 dB at 1.0 x Ring
                float tail = i > len - rate * 0.02f ? (len - i) / (rate * 0.02f) : 1f;
                float ph = MathF.Tau * n.Hz * t;
                float w = MathF.Sin(ph);
                foreach (var (h, amp) in timbre) w += amp * MathF.Sin(h * ph);
                buf[a + i] += n.Level * rise * fall * tail * w;
            }
        }
        float peak = 1e-6f;
        foreach (var v in buf) peak = MathF.Max(peak, MathF.Abs(v));
        for (int i = 0; i < buf.Length; i++) buf[i] *= 0.9f / peak;
        return buf;
    }

    /// <summary>One note that swells in and out, raised-cosine, with a slight slow vibrato.</summary>
    private static float[] Swell(int rate, float hz, float seconds)
    {
        var buf = new float[(int)(seconds * rate)];
        double ph = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            float t = i / (float)rate;
            float env = 0.5f - 0.5f * MathF.Cos(MathF.Tau * t / seconds);
            ph += MathF.Tau * hz * (1f + 0.004f * MathF.Sin(MathF.Tau * 5f * t)) / rate;
            buf[i] = 0.9f * env * (float)(Math.Sin(ph) + 0.1 * Math.Sin(2 * ph));
        }
        return buf;
    }

    // ── What the player says ────────────────────────────────────────────────────────────────

    /// <summary>/beacons: every category, on or off and why. /beacons door [on|off], every N,
    /// louder, quieter.</summary>
    public string Command(string[] args)
    {
        if (args.Length == 0)
        {
            var parts = new List<string>();
            foreach (var c in Beacons.Categories)
            {
                var p = PolicyFor(c);
                string state = IsOn(c) ? "on" : "off";
                string why = p switch
                {
                    Beacons.Policy.ForcedOn => ", always on for this map",
                    Beacons.Policy.Forbidden => ", not allowed on this map",
                    _ => "",
                };
                parts.Add($"{c} {state}{why}");
            }
            string list = string.Join(". ", parts);
            return char.ToUpperInvariant(list[0]) + list[1..] + $". Each sounds every {_prefs.Every:0.#} seconds,"
                 + $" at {_prefs.LevelDb:+0;-0;0} decibels."
                 + " Say slash beacons and a name to switch one, slash beacons every and a number of seconds,"
                 + " or slash beacons louder or quieter.";
        }

        // /beacons louder | quieter — 2 dB a step, kept with the rest.
        if (args[0].Equals("louder", StringComparison.OrdinalIgnoreCase) || args[0].Equals("quieter", StringComparison.OrdinalIgnoreCase)
            || args[0].Equals("softer", StringComparison.OrdinalIgnoreCase))
        {
            float step = args[0].Equals("louder", StringComparison.OrdinalIgnoreCase) ? LevelStepDb : -LevelStepDb;
            double before = _prefs.LevelDb;
            _prefs.SetLevel(before + step);
            if (_prefs.LevelDb == before)
                return step > 0 ? "Beacons are as loud as they go." : "Beacons are as quiet as they go.";
            return $"Beacons {(step > 0 ? "louder" : "quieter")}, {_prefs.LevelDb:+0;-0;0} decibels.";
        }

        // /beacons every 2.5 — how long between soundings, the player's own.
        if (args[0].Equals("every", StringComparison.OrdinalIgnoreCase) || args[0].Equals("interval", StringComparison.OrdinalIgnoreCase))
        {
            if (args.Length < 2 || !double.TryParse(args[1], System.Globalization.NumberStyles.Float,
                                                    System.Globalization.CultureInfo.InvariantCulture, out double every))
                return $"Beacons sound every {_prefs.Every:0.#} seconds. Say slash beacons every and a number of seconds, "
                     + $"from {MinEvery:0.#} to {MaxEvery:0}.";
            _prefs.SetEvery(every);
            _next.Clear();          // start the new rhythm now, not after the old gap
            return $"Beacons sound every {_prefs.Every:0.#} seconds.";
        }

        string cat = args[0].ToLowerInvariant().TrimEnd('s');
        if (cat == "stair") cat = Beacons.Stairs;
        if (!Beacons.IsCategory(cat))
            return $"There is no beacon called {args[0]}. There are {string.Join(", ", Beacons.Categories)}.";
        var policy = PolicyFor(cat);
        if (!Beacons.PlayerMayChange(policy))
            return policy == Beacons.Policy.ForcedOn
                ? $"This map keeps {cat} beacons on."
                : $"This map does not allow {cat} beacons.";

        bool on = args.Length > 1 ? !args[1].Equals("off", StringComparison.OrdinalIgnoreCase) : !IsOn(cat);
        _prefs.Set(cat, on);
        return $"{char.ToUpper(cat[0])}{cat[1..]} beacons {(on ? "on" : "off")}.";
    }
}

/// <summary>
/// The player's beacon choices (categories on or off, interval, level), kept in beacons.json beside
/// client.json in the settings folder (<see cref="SettingsFolder"/>). A category never touched has no entry
/// and follows the map's default.
/// </summary>
public sealed class BeaconPreferences
{
    private readonly string? _path;
    private readonly Dictionary<string, bool> _choices;

    /// <summary>Seconds between one beacon's soundings, the player's choice.</summary>
    public double Every { get; private set; } = BeaconAids.DefaultEvery;
    /// <summary>How much louder than the doorbell level every beacon is, dB, the player's choice.</summary>
    public double LevelDb { get; private set; } = BeaconAids.DefaultLevelDb;

    private BeaconPreferences(string? path, Dictionary<string, bool> choices, double every = BeaconAids.DefaultEvery,
                              double levelDb = BeaconAids.DefaultLevelDb)
    {
        _path = path;
        _choices = choices;
        Every = every;
        LevelDb = levelDb;
    }

    /// <summary>A store that is never written, for tests.</summary>
    public static BeaconPreferences InMemory() => new(null, new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The player's own file.</summary>
    public static string DefaultPath => SettingsFolder.File("beacons.json");

    /// <summary>The choices kept in <paramref name="path"/>, the player's own file when none is named;
    /// every change is written back to it.</summary>
    public static BeaconPreferences Load(string? path = null)
    {
        path ??= DefaultPath;
        var choices = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        double every = BeaconAids.DefaultEvery, level = BeaconAids.DefaultLevelDb;
        try
        {
            // One object: true or false per category, "every" (seconds) and "level" (dB), each optional.
            if (File.Exists(path))
                using (var doc = JsonDocument.Parse(File.ReadAllText(path)))
                    foreach (var p in doc.RootElement.EnumerateObject())
                    {
                        if (p.Name == "every" && p.Value.ValueKind == JsonValueKind.Number) every = p.Value.GetDouble();
                        else if (p.Name == "level" && p.Value.ValueKind == JsonValueKind.Number) level = p.Value.GetDouble();
                        else if (p.Value.ValueKind is JsonValueKind.True or JsonValueKind.False) choices[p.Name] = p.Value.GetBoolean();
                    }
        }
        catch (Exception ex) { Log.Warning("Beacon preferences at {Path} could not be read: {Error}", path, ex.Message); }
        return new BeaconPreferences(path, choices, Math.Clamp(every, BeaconAids.MinEvery, BeaconAids.MaxEvery),
                                     Math.Clamp(level, BeaconAids.MinLevelDb, BeaconAids.MaxLevelDb));
    }

    public void SetEvery(double seconds)
    {
        Every = Math.Clamp(seconds, BeaconAids.MinEvery, BeaconAids.MaxEvery);
        Save();
    }

    public void SetLevel(double db)
    {
        LevelDb = Math.Clamp(db, BeaconAids.MinLevelDb, BeaconAids.MaxLevelDb);
        Save();
    }

    public bool? Choice(string category) => _choices.TryGetValue(category, out bool on) ? on : null;

    public void Set(string category, bool on)
    {
        _choices[category] = on;
        Save();
    }

    private void Save()
    {
        if (_path == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var all = new Dictionary<string, object>();
            foreach (var (k, v) in _choices) all[k] = v;
            all["every"] = Every;
            all["level"] = LevelDb;
            File.WriteAllText(_path, JsonSerializer.Serialize(all));
        }
        catch (Exception ex) { Log.Warning("Beacon preferences could not be saved to {Path}: {Error}", _path, ex.Message); }
    }
}
