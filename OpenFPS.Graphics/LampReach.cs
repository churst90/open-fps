using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Where a building lamp's room is and how its light can leave it (docs/GRAPHICS.md, stage 9): the fixture is a box
/// filling its room, and light leaves only through a doorway, a glass panel, a portal or an open side. A lamp whose
/// room the eye is not in and whose openings the eye cannot see is not a light in the picture.
/// </summary>
public sealed class LampReach
{
    /// <summary>A rectangle opening light can cross: <see cref="AxisX"/> across, <see cref="AxisY"/> up.</summary>
    public readonly record struct Opening(Vector3 Centre, Vector3 AxisX, Vector3 AxisY, float HalfWidth, float HalfHeight);

    /// <summary>One room's bounds (its fixture's box) and its openings.</summary>
    public sealed class Room
    {
        public Vector3 Centre { get; }
        public Quaternion Turn { get; }
        public Vector3 Size { get; }

        /// <summary>The flooded room's id when the snapshot has one, else 0.</summary>
        public int SourceRoom { get; init; }

        private readonly List<Opening> _openings = new();

        public IReadOnlyList<Opening> Openings => _openings;

        public Room(Vector3 centre, Quaternion turn, Vector3 size)
        {
            Centre = centre;
            Turn = turn.LengthSquared() < 1e-6f ? Quaternion.Identity : Quaternion.Normalize(turn);
            Size = size;
        }

        public void Add(in Opening opening) => _openings.Add(opening);

        public bool Contains(Vector3 point) => LocalAbs(point).X <= Size.X * 0.5f + 0.01f
                                            && LocalAbs(point).Y <= Size.Y * 0.5f + 0.01f
                                            && LocalAbs(point).Z <= Size.Z * 0.5f + 0.01f;

        public bool Near(Vector3 point, float margin)
        {
            var local = LocalAbs(point);
            return local.X <= Size.X * 0.5f + margin && local.Y <= Size.Y * 0.5f + margin && local.Z <= Size.Z * 0.5f + margin;
        }

        private Vector3 LocalAbs(Vector3 point)
            => Vector3.Abs(Vector3.Transform(point - Centre, Quaternion.Conjugate(Turn)));
    }

    private readonly Dictionary<int, Room> _byFixture;

    private LampReach(Dictionary<int, Room> byFixture) => _byFixture = byFixture;

    public static LampReach From(IEnumerable<(int FixtureId, Room Room)> rooms)
    {
        var byFixture = new Dictionary<int, Room>();
        foreach (var (fixtureId, room) in rooms) byFixture[fixtureId] = room;
        return new LampReach(byFixture);
    }

    public Room? For(int fixtureId) => _byFixture.TryGetValue(fixtureId, out var room) ? room : null;

    /// <summary>
    /// Whether light from a lamp in <paramref name="room"/> can reach <paramref name="eye"/>: the eye is inside the
    /// room, or can see one of its openings through the world (glass lets sight through, shut opaque leaves do not).
    /// </summary>
    public bool Reaches(Room room, Vector3 eye, TriangleWorld? world, RoomCells? cells = null)
    {
        if (world == null) return true;
        if (room.Contains(eye)) return true;
        if (cells != null && room.SourceRoom != 0 && cells.TryAirAt(eye, out int eyeRoom) && eyeRoom == room.SourceRoom) return true;
        var filter = new SkyView.ThroughGlass();
        foreach (var opening in room.Openings)
        {
            // An opening on the far side of the room can only be reached through another of its openings, which is
            // nearer and visible itself; skipping it saves a ray through the room's wall.
            if (CrossesRoom(room, eye, opening.Centre)) continue;
            if (Sees(eye, opening.Centre, world, ref filter)) return true;
            // A few points off the centre keep a mullion, leaf edge or lamp fitting from hiding a whole opening.
            float x = opening.HalfWidth * 0.66f, y = opening.HalfHeight * 0.66f;
            if (Sees(eye, opening.Centre + opening.AxisX * x, world, ref filter)) return true;
            if (Sees(eye, opening.Centre - opening.AxisX * x, world, ref filter)) return true;
            if (Sees(eye, opening.Centre + opening.AxisY * y, world, ref filter)) return true;
            if (Sees(eye, opening.Centre - opening.AxisY * y, world, ref filter)) return true;
        }
        return false;
    }

    /// <summary>Whether the line from the eye to a point on an opening reaches it without an opaque face in the way.</summary>
    public static bool Sees(Vector3 eye, Vector3 point, TriangleWorld world)
    {
        var filter = new SkyView.ThroughGlass();
        return Sees(eye, point, world, ref filter);
    }

    private static bool Sees(Vector3 eye, Vector3 point, TriangleWorld world, ref SkyView.ThroughGlass filter)
    {
        Vector3 to = point - eye;
        float distance = to.Length();
        if (distance < 0.05f) return true;
        return !world.Any(eye, to / distance, distance + 0.02f, GeometryLayers.Physical, RayFaces.Both, ref filter);
    }

    private static bool CrossesRoom(LampReach.Room room, Vector3 eye, Vector3 point)
    {
        var inv = Quaternion.Conjugate(room.Turn);
        var o = Vector3.Transform(eye - room.Centre, inv);
        var to = Vector3.Transform(point - room.Centre, inv) - o;
        var half = room.Size * 0.5f;
        float t0 = 0f, t1 = 1f;
        for (int i = 0; i < 3; i++)
        {
            float origin = i == 0 ? o.X : i == 1 ? o.Y : o.Z;
            float d = i == 0 ? to.X : i == 1 ? to.Y : to.Z;
            float h = i == 0 ? half.X : i == 1 ? half.Y : half.Z;
            if (MathF.Abs(d) < 1e-6f)
            {
                if (MathF.Abs(origin) > h) return false;
                continue;
            }
            float ta = (-h - origin) / d, tb = (h - origin) / d;
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = MathF.Max(t0, ta);
            t1 = MathF.Min(t1, tb);
            if (t0 > t1) return false;
        }
        // A short sliver at the endpoint is the opening's own wall thickness; a real crossing is longer.
        return (t1 - t0) * to.Length() > 0.5f;
    }
}
