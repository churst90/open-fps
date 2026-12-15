using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Physics;
using OpenFPS.Server.Repositories;

namespace OpenFPS.Server.Systems;

/// <summary>The kinds of place somebody with nowhere to live spends their day.</summary>
public enum HauntKind
{
    /// <summary>A bus stop: a shelter with a roof, people waiting, and a bus to ride.</summary>
    BusStop,
    /// <summary>The pavement outside a building's front entrance (a shop's, when the map has shops):
    /// people going in and out to ask.</summary>
    Doorway,
    /// <summary>Just inside an apartment building's front entrance: warm and dry, and somewhere to be
    /// at night.</summary>
    Lobby,
    /// <summary>An open square or a park: people crossing it, somewhere to sit by day.</summary>
    Square,
}

/// <summary>
/// One place a character goes. <see cref="Stand"/> is where they stand there, on the ground.
/// <see cref="Access"/> is where it joins the pavements; the way there ends at it and then steps to
/// <see cref="Stand"/>. A lobby has its door: <see cref="Outside"/> on the street and <see cref="Inside"/>
/// past it. A bus stop has the point on the road where the bus stands (<see cref="StopAt"/>).
/// </summary>
public sealed class Haunt
{
    public required string Name;
    public required HauntKind Kind;
    public required Vector3 Stand;
    /// <summary>Where they face, standing there: the street, mostly.</summary>
    public float Facing;
    public Vector2 Access;
    public int AccessEdge = -1;
    public int Door = -1;
    public Vector3 Outside, Inside;
    public Vector3 StopAt;

    public override string ToString() => Name;
}

/// <summary>
/// Finds the places on a map a homeless man would spend his day, from what the map is: its bus stops
/// (RoadStops of kind bus_stop, with the shelter beside them), its buildings' front entrances (the
/// pavement outside each, and, where the door opens onto a stairwell, lobby or hall, the inside of it),
/// and its open squares and parks. Nothing on the map names a place for him.
/// </summary>
public static class HauntFinder
{
    /// <summary>A shelter's parts this near a bus stop are that stop's shelter, metres.</summary>
    public const float ShelterMetres = 8f;

    /// <summary>Two entrances of the same name nearer than this are one: the two leaves of a bi-parting door.</summary>
    public const float SameEntranceMetres = 2f;

    /// <summary>Entrances looked at, and places joined to the pavements, between two steps of
    /// <see cref="FindSteps"/>: a few milliseconds each.</summary>
    public const int EntrancesPerStep = 4, AccessPerStep = 4;

    public static List<Haunt> Find(IPeopleWorld world, MapData data, Pavements paths,
                                   IReadOnlyList<Pavements.Solid> solids)
    {
        List<Haunt>? found = null;
        foreach (var step in FindSteps(world, data, paths, solids)) found = step ?? found;
        return found!;
    }

    /// <summary>
    /// <see cref="Find"/> in steps: null at each pause, then the places. The city's take most of a second in
    /// one go, so a host that cannot stall a tick takes a step a tick; the answer is the same however it is
    /// stepped, while the world holds still.
    /// </summary>
    public static IEnumerable<List<Haunt>?> FindSteps(IPeopleWorld world, MapData data, Pavements paths,
                                                      IReadOnlyList<Pavements.Solid> solids)
    {
        var found = new List<Haunt>();
        float Ground(Vector3 p)
        {
            float g = world.Ground(new Vector3(p.X, MathF.Max(p.Y, 0.3f), p.Z));
            return g < -900f ? p.Y : g;
        }

        // ── Bus stops ───────────────────────────────────────────────────────────────────────────
        var shelterParts = new List<Vector3>();
        var boxes = new List<NamedBox>();
        world.NamedBoxes(boxes);
        foreach (var box in boxes)
        {
            string name = box.Name;
            if (name.Contains("shelter", StringComparison.OrdinalIgnoreCase)
                && !name.Contains("roof", StringComparison.OrdinalIgnoreCase) && box.Solid && !box.Moves)
                shelterParts.Add(box.Centre);
        }
        yield return null;
        foreach (var stop in data.RoadStops ?? new List<RoadStopData>())
        {
            if (!string.Equals(stop.Kind, "bus_stop", StringComparison.OrdinalIgnoreCase)) continue;
            var s2 = new Vector2(stop.Position.X, stop.Position.Z);
            var near = shelterParts.Where(p => Vector2.Distance(new Vector2(p.X, p.Z), s2) < ShelterMetres).ToList();
            Vector2 stand;
            if (near.Count > 0)
                stand = near.Aggregate(Vector2.Zero, (sum, p) => sum + new Vector2(p.X, p.Z)) / near.Count;
            else
            {
                // No shelter: on the pavement beside the stop.
                stand = paths.IsEmpty ? s2 : paths.Nearest(s2, out _);
            }
            stand = NearestClear(stand, solids);
            var toRoad = s2 - stand;
            var h = new Haunt
            {
                Name = string.IsNullOrWhiteSpace(stop.Name) ? "the bus stop" : $"the bus stop, {stop.Name}",
                Kind = HauntKind.BusStop,
                Stand = new Vector3(stand.X, 0f, stand.Y),
                Facing = MathF.Atan2(toRoad.X, toRoad.Y),
                StopAt = stop.Position,
            };
            h.Stand = h.Stand with { Y = Ground(h.Stand) };
            found.Add(h);
        }

        yield return null;

        // ── Entrances: the pavement outside, and the lobby in ──────────────────────────────────
        var regions = new List<RegionBody>();
        world.Regions(regions);
        var entranceWorld = new PeopleEntranceWorld(world, regions);
        var entrances = new List<EntranceBody>();
        world.Entrances(entrances);
        int looked = 0;
        foreach (var entrance in entrances)
        {
            if (++looked % EntrancesPerStep == 0) yield return null;
            if (!Entrances.IsEntrance(entranceWorld, entrance)) continue;
            DoorBody door = default;
            bool hasDoor = entrance.Door && world.TryDoor(entrance.Id, out door);
            if (entrance.Door && !hasDoor) continue;
            var centre = hasDoor ? door.Doorway.Centre : entrance.Position;
            var rotation = hasDoor ? door.Doorway.Rotation : entrance.Rotation;
            float floor = hasDoor ? centre.Y - door.LeafSize.Y * 0.5f : centre.Y - entrance.Size.Y * 0.5f;
            if (floor > 2.5f) continue;                                   // an upstairs entrance
            var through = Vector3.Transform(Vector3.UnitZ, rotation); through.Y = 0f;
            if (through.LengthSquared() < 1e-6f) continue;
            through = Vector3.Normalize(through);
            // The street side: the key side of a door that has one, else the side nearer a pavement.
            float street = hasDoor && door.KeyedSide != 0f ? MathF.Sign(door.KeyedSide) : 0f;
            if (street == 0f && !paths.IsEmpty)
            {
                var plus = centre + through * 2f; var minus = centre - through * 2f;
                street = Vector2.Distance(paths.Nearest(new Vector2(plus.X, plus.Z), out _), new Vector2(plus.X, plus.Z))
                       <= Vector2.Distance(paths.Nearest(new Vector2(minus.X, minus.Z), out _), new Vector2(minus.X, minus.Z)) ? 1f : -1f;
            }
            if (street == 0f) street = 1f;
            var n = through * street;                                     // out, toward the street
            // A door's leaf swings out over the pavement, and a door does not open through somebody standing in its
            // sweep (DoorSystem), so he waits a leaf's width off. An opening with no leaf has no sweep to clear.
            float leaf = hasDoor ? MathF.Max(door.LeafSize.X, door.LeafSize.Z) : 0f;
            float standOff = hasDoor ? MathF.Max(0.9f, leaf + 0.6f) : 0.9f;
            var outside = centre + n * standOff; outside.Y = Ground(outside);
            var inside = centre - n * 1.4f;
            if (Pavements.Blocked(solids, new Vector2(inside.X, inside.Z), floor)) inside = centre - n * 0.9f;
            inside.Y = Ground(inside with { Y = floor + 0.3f });
            string name = Entrances.Name(entranceWorld, entrance);
            string building = BuildingOf(name);

            // Beside the entrance, back against the wall: a doorway is somewhere to stand out of the way,
            // and clear of the leaf's sweep, which reaches a leaf's width past its hinge.
            var along = new Vector3(n.Z, 0f, -n.X);
            Vector3? beside = null;
            float clear = hasDoor ? 1.5f * leaf + 0.4f : 1.0f;
            foreach (float a in new[] { clear, -clear, clear + 1f, -clear - 1f })
            {
                var p = centre + n * 0.55f + along * a;
                if (!Pavements.Blocked(solids, new Vector2(p.X, p.Z), floor)) { beside = p; break; }
            }
            if (beside is { } b)
                found.Add(new Haunt
                {
                    Name = $"outside {name}",
                    Kind = HauntKind.Doorway,
                    Stand = b with { Y = Ground(b) },
                    Facing = MathF.Atan2(n.X, n.Z),
                    Door = hasDoor ? door.Id : -1, Outside = outside, Inside = inside,
                });

            // Inside, if inside is a hall of some kind and not somebody's flat. A lobby is entered through its
            // door, so an opening with no leaf is a way through, not a place to wait inside.
            if (!hasDoor) continue;
            string? room = world.PlaceAt(inside + new Vector3(0f, 1f, 0f));
            if (room == null || !IsLobby(room))
                Serilog.Log.Debug("Haunts: {Door} opens onto {Room}, not a lobby.", name, room ?? "nowhere named");
            // Where he waits: clear of the doorway, deeper in or to one side, since anybody standing in it
            // holds the closer off and the door stands open the whole time (Cody, 2026-10-08).
            Vector3 ClearOfTheDoorway()
            {
                foreach (float deep in new[] { leaf + 0.4f, leaf + 1.0f, 1.4f })
                foreach (float side in new[] { 0f, leaf * 0.5f + 0.8f, -(leaf * 0.5f + 0.8f) })
                {
                    var p = centre - n * deep + along * side;
                    if (Pavements.Blocked(solids, new Vector2(p.X, p.Z), floor)) continue;
                    p.Y = Ground(p with { Y = floor + 0.3f });
                    if (!world.InDoorway(door.Id, p)) return p;
                }
                return inside;
            }
            if (room != null && IsLobby(room))
                found.Add(new Haunt
                {
                    Name = $"the lobby of {building}",
                    Kind = HauntKind.Lobby,
                    Stand = ClearOfTheDoorway(),
                    // Facing the door, as somebody waiting out of the weather does.
                    Facing = MathF.Atan2(n.X, n.Z),
                    Door = door.Id, Outside = outside, Inside = inside,
                });
        }

        yield return null;

        // ── Squares and parks ───────────────────────────────────────────────────────────────────
        foreach (var r in regions)
        {
            if (r.Indoor || !IsSquare(r.Name)) continue;
            var c = new Vector2(r.Centre.X, r.Centre.Z);
            Vector2? clear = null;
            foreach (float radius in new[] { 0f, 4f, 7f, 10f })
                for (int k = 0; k < (radius == 0f ? 1 : 8) && clear == null; k++)
                {
                    float a = k * MathF.PI / 4f;
                    var p = c + new Vector2(MathF.Sin(a), MathF.Cos(a)) * radius;
                    if (!Pavements.Blocked(solids, p)) clear = p;
                }
            if (clear is not { } spot) continue;
            var stand = new Vector3(spot.X, 0f, spot.Y);
            found.Add(new Haunt { Name = r.Name, Kind = HauntKind.Square, Stand = stand with { Y = Ground(stand) } });
        }

        // The two leaves of a bi-parting door are one entrance, the same place named twice.
        var unique = new List<Haunt>(found.Count);
        foreach (var h in found)
        {
            if (!unique.Any(u => u.Kind == h.Kind && u.Name == h.Name && Vector3.Distance(u.Stand, h.Stand) < SameEntranceMetres))
                unique.Add(h);
        }
        found = unique;

        // Where each joins the pavements: the nearest point on them it can walk to in a straight line.
        int joined = 0;
        foreach (var h in found)
        {
            if (++joined % AccessPerStep == 0) yield return null;
            // A lobby is reached through its door, from the pavement outside it.
            var from = h.Kind == HauntKind.Lobby ? new Vector2(h.Outside.X, h.Outside.Z) : new Vector2(h.Stand.X, h.Stand.Z);
            if (paths.IsEmpty) { h.Access = from; continue; }
            (Vector2 At, int Edge) pick = (paths.Nearest(from, out int edge), edge);
            // The twelve nearest, and the solids that lie anywhere near the lines to them: each line is
            // tried every quarter metre, and every try would otherwise read every solid on the map.
            var cands = paths.NearestPoints(from).Take(12).ToList();
            var lo = from; var hi = from;
            foreach (var cand in cands) { lo = Vector2.Min(lo, cand.At); hi = Vector2.Max(hi, cand.At); }
            var near = Pavements.Near(solids, lo, hi);
            foreach (var cand in cands)
                if (!Pavements.LineBlocked(near, from, cand.At)) { pick = cand; break; }
            h.Access = pick.At;
            h.AccessEdge = pick.Edge;
        }
        // In a fixed order, so every choice made from the list is the same every time.
        yield return found.OrderBy(h => h.Kind).ThenBy(h => h.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>"Marlow Tower" from "Marlow Tower front entrance", "1 Elm Street" from its back door.</summary>
    public static string BuildingOf(string doorName)
    {
        foreach (string suffix in new[] { " front entrance", " back entrance", " entrance", " front door", " back door", " door" })
        {
            int at = doorName.IndexOf(suffix, StringComparison.OrdinalIgnoreCase);
            if (at > 0) return doorName[..at];
        }
        return doorName;
    }

    /// <summary>A hall inside a front door: a stairwell (its stairs and landings), a lobby, a foyer, a hall or a corridor, and not a flat.</summary>
    public static bool IsLobby(string room)
    {
        string r = room.ToLowerInvariant();
        if (r.Contains("flat") || r.Contains("apartment ")) return false;
        return r.Contains("stair") || r.Contains("landing") || r.Contains("lobby") || r.Contains("foyer") || r.Contains("hall") || r.Contains("corridor");
    }

    /// <summary>The people view as the entrance rule asks it: its regions, and the ground under a sill.</summary>
    private sealed class PeopleEntranceWorld : IEntranceWorld
    {
        private readonly IPeopleWorld _world;
        private readonly Dictionary<int, RegionBody> _regions;
        private readonly List<PhysicsBody> _scratch = new();

        public PeopleEntranceWorld(IPeopleWorld world, List<RegionBody> regions)
        {
            _world = world;
            _regions = regions.ToDictionary(r => r.Id);
        }

        public bool Outdoors(int regionId)
            => regionId < 0 || (_regions.TryGetValue(regionId, out var r) && !r.Indoor);

        public string? RegionName(int regionId)
            => _regions.TryGetValue(regionId, out var r) ? r.Name : null;

        public bool FloorNear(Vector3 above, float step, int ownId)
        {
            float floor = Footing.GroundOn(_world, above, ownId, null, _scratch, out _);
            return MathF.Abs(floor - (above.Y - step)) <= step;
        }
    }

    /// <summary>An open place people cross and sit in: a square, a plaza, a park (not its path or its halt).</summary>
    public static bool IsSquare(string name)
    {
        string r = name.ToLowerInvariant();
        if (r.Contains("halt") || r.Contains("station") || r.Contains("path") || r.Contains("parking")) return false;
        return r.Contains("square") || r.Contains("plaza") || r.EndsWith(" park") || r == "park";
    }

    private static Vector2 NearestClear(Vector2 p, IReadOnlyList<Pavements.Solid> solids)
    {
        if (!Pavements.Blocked(solids, p)) return p;
        foreach (float r in new[] { 0.4f, 0.8f, 1.2f, 1.6f, 2.0f })
            for (int k = 0; k < 8; k++)
            {
                float a = k * MathF.PI / 4f;
                var q = p + new Vector2(MathF.Sin(a), MathF.Cos(a)) * r;
                if (!Pavements.Blocked(solids, q)) return q;
            }
        return p;
    }
}
