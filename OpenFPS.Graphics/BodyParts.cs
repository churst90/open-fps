using System.Numerics;
using OpenFPS.Geometry;
using static OpenFPS.Graphics.MeasuredBody;

namespace OpenFPS.Graphics;

/// <summary>
/// The small fittings of the built bodies (docs/VEHICLE_FLEET.md step 1): mirrors, door handles, chrome and rubber
/// trim, plates, wipers and an aerial. Each kind is one parametric shape sized from docs/VEHICLE_SOURCES.md Part B
/// and placed on anchors the outline gives (its doors, side windows, belt, sill, windscreen and ends), so every body
/// gets them without hand-placed coordinates. A body's model year selects the period's kind and finish; its JSON may
/// override a kind or finish where its real counterpart differed.
/// </summary>
internal static class BodyParts
{
    internal enum Kind
    {
        MirrorHousing, MirrorGlass, MirrorStalk, Handle, HandleRecess, Lock,
        WindowSurround, DripRail, BeltMoulding, RockerMoulding, ArchLip,
        Plate, PlateFrame, PlateLamp, Wiper, Aerial,
    }

    /// <summary>One piece of a body's fittings in the body's frame, one material slot each, with the outward hint of
    /// each of its triangles for the test that checks it is wound out.</summary>
    internal sealed record Piece(Kind Kind, Slot Slot, int Door, int Side, MeshAsset Shape, Vector3[] Outward);

    /// <summary>What a body gains: the logical pieces for the tests, their shapes grouped by door and slot for the
    /// picture, and the triangles in all.</summary>
    internal sealed record Made(IReadOnlyList<Piece> Pieces, IReadOnlyList<MountedPart> Mounted, int Triangles);

    internal static Made Build(Outline o, Fit fit, IReadOnlyList<CarFittings.DoorPanel> doors)
    {
        var pieces = new List<Piece>();
        AddMirrors(o, fit, doors, pieces);
        AddHandles(o, fit, pieces);
        return new Made(pieces, Group(pieces), pieces.Sum(p => p.Shape.TriangleCount));
    }

    // Shapes the picture draws: pieces of one door and slot joined into one mesh, so a car's fittings are a handful of
    // draws rather than a mesh a strip.
    private static List<MountedPart> Group(IReadOnlyList<Piece> pieces)
    {
        var order = new List<(int Door, Slot Slot)>();
        var groups = new Dictionary<(int Door, Slot Slot), List<Piece>>();
        foreach (var p in pieces)
        {
            var key = (p.Door, p.Slot);
            if (!groups.TryGetValue(key, out var list)) { groups[key] = list = new(); order.Add(key); }
            list.Add(p);
        }
        var mounted = new List<MountedPart>(order.Count);
        foreach (var key in order)
        {
            var list = groups[key];
            var v = new List<Vector3>();
            var i = new List<int>();
            foreach (var p in list)
            {
                int at = v.Count;
                v.AddRange(p.Shape.Vertices);
                foreach (int n in p.Shape.Indices) i.Add(at + n);
            }
            mounted.Add(new MountedPart(key.Door, (byte)key.Slot,
                new MeshAsset(v.ToArray(), i.ToArray(), new byte[i.Count / 3], closed: false, convex: false)));
        }
        return mounted;
    }

    // A mesh being built: each triangle's winding is turned to agree with the outward hint, so no face is drawn inside
    // out; a degenerate triangle is dropped.
    private sealed class MeshBuilder
    {
        public readonly List<Vector3> V = new();
        public readonly List<int> I = new();
        public readonly List<Vector3> Out = new();

        public int Add(Vector3 p) { V.Add(p); return V.Count - 1; }

        public void Tri(int a, int b, int c, Vector3 outward)
        {
            var n = Vector3.Cross(V[b] - V[a], V[c] - V[a]);
            if (n.LengthSquared() < 1e-14f) return;
            if (outward.LengthSquared() < 1e-12f) outward = n;
            if (Vector3.Dot(n, outward) < 0f) (b, c) = (c, b);
            I.Add(a); I.Add(b); I.Add(c);
            Out.Add(Vector3.Normalize(outward));
        }

        public void Quad(int a, int b, int c, int d, Vector3 outward)
        {
            Tri(a, b, c, outward);
            Tri(a, c, d, outward);
        }

        public void Into(List<Piece> pieces, Kind kind, Slot slot, int door, int side)
        {
            if (I.Count == 0) return;
            pieces.Add(new Piece(kind, slot, door, side,
                new MeshAsset(V.ToArray(), I.ToArray(), new byte[I.Count / 3], closed: false, convex: false),
                Out.ToArray()));
        }
    }

    private enum Finish { Chrome, Black, Body }
    private enum MirrorKind { Round, Bullet, Sail, Aero, Rounded, Bus }

    private sealed record MirrorPlan(MirrorKind Kind, bool Round, bool Bus, float GlassW, float GlassH, float HousingW,
                                     float HousingH, float Depth, float Inset, float CentreOffset, Finish Finish, bool Both);

    // The constants Claude can turn by one number for the pictures: the toe-out angle of every mirror, the period
    // placement below the belt and behind the front edge (Part B's 100-160 mm and 60-120 mm), and the 52 mm glass
    // inner-edge standoff of the 1990s sample [T4].
    private const float MirrorToeDegrees = 5f;
    private const float MirrorBelowBeltEarly = 0.13f;
    private const float MirrorBelowBeltEighty = 0.10f;
    private const float MirrorBehindDoorEdge = 0.09f;
    private const float MirrorGlassOutboard = 0.052f;

    private static void AddMirrors(Outline o, Fit fit, IReadOnlyList<CarFittings.DoorPanel> doors, List<Piece> pieces)
    {
        var plan = MirrorFor(o);
        float across = fit.Width / o.Width;
        int nDoors = o.Doors.Length;
        var sides = plan.Both ? new[] { -1, 1 } : new[] { -1 };
        foreach (int side in sides)
        {
            int frontLocal = -1;
            float best = float.NegativeInfinity;
            for (int d = 0; d < nDoors; d++)
            {
                float front = o.Doors[d].Max(p => p.X);
                if (front > best) { best = front; frontLocal = d; }
            }
            int doorIndex = frontLocal >= 0 && nDoors > 0 ? (side < 0 ? 0 : nDoors) + frontLocal : -1;
            if (doorIndex >= doors.Count) doorIndex = -1;

            float s, y;
            if (plan.Bus)
            {
                (s, y) = FrontWindowAnchor(o);
            }
            else if (frontLocal >= 0)
            {
                var door = o.Doors[frontLocal];
                float front = door.Max(p => p.X);
                float belt = At(o.Belt, front - MirrorBehindDoorEdge);
                if (o.Year < 1980)
                {
                    s = front - MirrorBehindDoorEdge;
                    y = belt - MirrorBelowBeltEarly;
                }
                else
                {
                    s = WindowFrontS(o, front) - 0.04f;
                    float below = o.Year >= 1990 && o.Bed != null ? 0.04f : o.Year >= 1990 ? 0.07f : MirrorBelowBeltEighty;
                    y = At(o.Belt, s) - below;
                }
                float lo = door.Min(p => p.Y) + 0.06f, hi = door.Max(p => p.Y) - 0.06f;
                y = Math.Clamp(y, lo, hi);
            }
            else
            {
                (s, y) = FrontWindowAnchor(o);
                y -= 0.07f;
            }

            Vector3 p0 = SidePoint(o, fit, across, side, s, y);
            Vector3 normal = SideNormal(o, fit, across, side, s, y);
            Vector3 head = p0 + normal * plan.CentreOffset;

            var housing = new MeshBuilder();
            var glass = new MeshBuilder();
            AddMirrorHead(housing, glass, head, side, plan);

            Finish finish = plan.Finish;
            Slot housingSlot = finish switch
            {
                Finish.Chrome => Slot.Chrome,
                Finish.Black => Slot.Trim,
                _ => doorIndex >= 0 ? Slot.Door : Slot.Panel,
            };
            Slot stalkSlot = plan.Kind is MirrorKind.Round or MirrorKind.Bullet
                ? finish == Finish.Chrome ? Slot.Chrome : Slot.Trim
                : Slot.Trim;

            var stalk = new MeshBuilder();
            Vector3 e = MirrorWidthAxis(side), n = MirrorFacing(side);
            float hw = plan.HousingW / 2f;
            if (plan.Bus)
            {
                foreach (float up in new[] { -0.11f, 0.11f })
                {
                    var start = SidePoint(o, fit, across, side, s, y + up) + normal * 0.005f;
                    var end = head + Vector3.UnitY * up
                              - new Vector3(side, 0f, 0f) * (hw * 0.7f) - n * (plan.Depth * 0.25f);
                    AddTube(stalk, start, end, 0.012f, 0.012f, 6);
                }
            }
            else if (plan.Kind is MirrorKind.Round or MirrorKind.Bullet)
            {
                Vector3 along = Vector3.Normalize(Vector3.Cross(normal, Vector3.UnitY));
                AddOvalDisc(stalk, p0, normal, along, Vector3.UnitY, 0.05f, 0.03f, 0.012f);
                var start = p0 + normal * 0.006f;
                var end = head - side * e * (hw * 0.88f) - n * (plan.Depth * 0.22f);
                AddTube(stalk, start, end, 0.015f, 0.013f, 6);
            }
            else
            {
                Vector3 along = Vector3.Normalize(Vector3.Cross(normal, Vector3.UnitY));
                AddOvalDisc(stalk, p0, normal, along, Vector3.UnitY, 0.055f, 0.045f, 0.012f);
                var start = p0 + normal * 0.006f;
                var end = head - side * e * (hw * 0.88f) - n * (plan.Depth * 0.2f);
                AddTube(stalk, start, end, 0.021f, 0.019f, 6);
            }

            housing.Into(pieces, Kind.MirrorHousing, housingSlot, doorIndex, side);
            glass.Into(pieces, Kind.MirrorGlass, Slot.MirrorGlass, doorIndex, side);
            stalk.Into(pieces, Kind.MirrorStalk, stalkSlot, doorIndex, side);
        }
    }

    private static MirrorPlan MirrorFor(Outline o)
    {
        string? overrideKind = o.Parts?.Mirror?.ToLowerInvariant();
        string? overrideFinish = o.Parts?.MirrorFinish?.ToLowerInvariant();
        bool pickup = o.Bed != null;
        bool bus = overrideKind == "bus";
        int year = o.Year;
        if (bus)
        {
            // Bus mirror sizes are ESTIMATES: Part B has no commercial-vehicle figure.
            return new(MirrorKind.Bus, Round: false, Bus: true, GlassW: 0.20f, GlassH: 0.32f, HousingW: 0.23f,
                       HousingH: 0.36f, Depth: 0.055f, Inset: 0.004f, CentreOffset: 0.335f, Finish.Black, Both: true);
        }

        MirrorKind kind;
        if (overrideKind != null)
            kind = overrideKind switch
            {
                "round" => MirrorKind.Round,
                "bullet" or "rectangular" => MirrorKind.Bullet,
                "sail" => MirrorKind.Sail,
                "aero" => MirrorKind.Aero,
                "rounded" => MirrorKind.Rounded,
                _ => DefaultKind(year),
            };
        else
            kind = DefaultKind(year);

        Finish finish = overrideFinish switch
        {
            "chrome" => Finish.Chrome,
            "black" or "satin black" => Finish.Black,
            "body" or "body colour" or "body-color" => Finish.Body,
            null => kind switch
            {
                MirrorKind.Sail => Finish.Black,
                MirrorKind.Aero => Finish.Body,
                _ when year < 1980 => Finish.Chrome,
                _ => Finish.Body,
            },
            _ => year < 1980 ? Finish.Chrome : Finish.Body,
        };
        bool both = o.Parts?.BothMirrors ?? year >= 1968;

        if (kind == MirrorKind.Round)
            // 1960s round: housing 114-122 mm, glass 98-108 mm [S10][S11]; stalk 40-70 mm falls out of the 102 mm
            // centre offset less the 59 mm radius; depth is an ESTIMATE.
            return new(MirrorKind.Round, Round: true, false, 0.103f, 0.103f, 0.118f, 0.118f, 0.085f, 0.004f, 0.102f,
                       finish, both);
        if (kind == MirrorKind.Bullet)
            // GM "bullet": glass 129.5 x 74.8 mm [S12]; housing 140-150 x 85-95 mm rounded from the measured parts,
            // depth an ESTIMATE.
            return new(MirrorKind.Bullet, Round: false, false, 0.1295f, 0.0748f, 0.145f, 0.088f, 0.085f, 0.004f, 0.115f,
                       finish, both);
        if (kind is MirrorKind.Sail or MirrorKind.Aero)
            // 1980s aero: E30 glass 155 x 95 mm [S15], housing 175-190 x 100-115 mm (ESTIMATE).
            return new(kind, Round: false, false, 0.155f, 0.095f, 0.182f, 0.112f, 0.095f, 0.004f, 0.115f, finish, both);
        // 1990s cars: 172 x 101 mm [T4]; pickups 187 x 125 and vans 184 x 116 [T6]; housing 22 x 18 mm larger
        // (ESTIMATE), glass inner edge 52 mm outboard [T4].
        if (pickup)
            return new(MirrorKind.Rounded, false, false, 0.187f, 0.125f, 0.211f, 0.143f, 0.105f, 0.004f,
                       MirrorGlassOutboard + 0.187f / 2f, finish, both);
        if (o.Doors.Length == 0 && o.SideWindows.Length <= 1)
            return new(MirrorKind.Rounded, false, false, 0.184f, 0.116f, 0.208f, 0.134f, 0.100f, 0.004f,
                       MirrorGlassOutboard + 0.184f / 2f, finish, both);
        return new(MirrorKind.Rounded, false, false, 0.172f, 0.101f, 0.194f, 0.119f, 0.100f, 0.004f,
                   MirrorGlassOutboard + 0.172f / 2f, finish, both);

        static MirrorKind DefaultKind(int year) => year switch
        {
            < 1968 => MirrorKind.Round,
            < 1980 => MirrorKind.Bullet,
            < 1990 => MirrorKind.Sail,
            _ => MirrorKind.Rounded,
        };
    }

    private static Vector3 MirrorFacing(int side)
    {
        float toe = MirrorToeDegrees * MathF.PI / 180f;
        return Vector3.Normalize(new Vector3(side * MathF.Sin(toe), 0f, -MathF.Cos(toe)));
    }

    private static Vector3 MirrorWidthAxis(int side)
    {
        float toe = MirrorToeDegrees * MathF.PI / 180f;
        return Vector3.Normalize(new Vector3(MathF.Cos(toe), 0f, side * MathF.Sin(toe)));
    }

    private static void AddMirrorHead(MeshBuilder housing, MeshBuilder glass, Vector3 centre, int side, MirrorPlan plan)
    {
        Vector3 e = MirrorWidthAxis(side), v = Vector3.UnitY, n = MirrorFacing(side);
        const int Sides = 16;
        float power = plan.Round ? 2f : plan.Kind == MirrorKind.Bullet ? 4f : 3.2f;
        float hw = plan.HousingW / 2f, hh = plan.HousingH / 2f;

        Vector3 Boundary(float angle, float scaleX, float scaleY = float.NaN)
        {
            if (float.IsNaN(scaleY)) scaleY = scaleX;
            float c = MathF.Cos(angle), s = MathF.Sin(angle);
            float x = MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 2f / power) * hw * scaleX;
            float y = MathF.Sign(s) * MathF.Pow(MathF.Abs(s), 2f / power) * hh * scaleY;
            return e * x + v * y;
        }
        Vector3 GlassBoundary(float angle)
            => Boundary(angle, plan.GlassW / plan.HousingW, plan.GlassH / plan.HousingH);

        float[] t = { 0f, 0.18f, 0.45f, 0.75f, 1f };
        float[] scale = { 1f, 1f, 0.97f, 0.86f, 0.55f };
        float[] along = { 0f, 0.08f, 0.28f, 0.62f, 1f };
        var rings = new int[t.Length][];
        for (int r = 0; r < t.Length; r++)
        {
            rings[r] = new int[Sides];
            for (int k = 0; k < Sides; k++)
                rings[r][k] = housing.Add(centre + Boundary(k * 2f * MathF.PI / Sides, scale[r]) - n * (plan.Depth * along[r]));
        }
        for (int r = 0; r + 1 < t.Length; r++)
            for (int k = 0; k < Sides; k++)
            {
                float mid = (k + 0.5f) * 2f * MathF.PI / Sides;
                var hint = Vector3.Normalize(Boundary(mid, 1f));
                housing.Quad(rings[r][k], rings[r][(k + 1) % Sides], rings[r + 1][(k + 1) % Sides], rings[r + 1][k], hint);
            }
        int front = housing.Add(centre - n * (plan.Depth * 1.02f));
        for (int k = 0; k < Sides; k++)
            housing.Tri(front, rings[^1][k], rings[^1][(k + 1) % Sides], -n);

        // The glass sits a few millimetres into the open rear face, its edge meeting the housing's rim lip.
        var rim = new int[Sides];
        for (int k = 0; k < Sides; k++)
            rim[k] = housing.Add(centre + GlassBoundary(k * 2f * MathF.PI / Sides) - n * plan.Inset);
        for (int k = 0; k < Sides; k++)
            housing.Quad(rings[0][k], rings[0][(k + 1) % Sides], rim[(k + 1) % Sides], rim[k], n);

        int gc = glass.Add(centre - n * (plan.Inset - 0.002f));
        var gr = new int[Sides];
        for (int k = 0; k < Sides; k++)
            gr[k] = glass.Add(centre + GlassBoundary(k * 2f * MathF.PI / Sides) - n * (plan.Inset + 0.001f));
        for (int k = 0; k < Sides; k++)
            glass.Tri(gc, gr[k], gr[(k + 1) % Sides], n);
    }

    private static void AddTube(MeshBuilder b, Vector3 a, Vector3 c, float radiusA, float radiusC, int sides)
    {
        var axis = c - a;
        if (axis.LengthSquared() < 1e-10f) return;
        var dir = Vector3.Normalize(axis);
        var u = MathF.Abs(dir.Y) > 0.9f ? Vector3.UnitX : Vector3.Normalize(Vector3.Cross(dir, Vector3.UnitY));
        var v = Vector3.Cross(dir, u);
        var ra = new int[sides];
        var rc = new int[sides];
        for (int k = 0; k < sides; k++)
        {
            float ang = k * 2f * MathF.PI / sides;
            var radial = u * MathF.Cos(ang) + v * MathF.Sin(ang);
            ra[k] = b.Add(a + radial * radiusA);
            rc[k] = b.Add(c + radial * radiusC);
        }
        for (int k = 0; k < sides; k++)
        {
            float mid = (k + 0.5f) * 2f * MathF.PI / sides;
            var hint = u * MathF.Cos(mid) + v * MathF.Sin(mid);
            b.Quad(ra[k], ra[(k + 1) % sides], rc[(k + 1) % sides], rc[k], hint);
        }
        int ca = b.Add(a);
        int cc = b.Add(c);
        for (int k = 0; k < sides; k++)
        {
            b.Tri(ca, ra[k], ra[(k + 1) % sides], -dir);
            b.Tri(cc, rc[k], rc[(k + 1) % sides], dir);
        }
    }

    private static void AddOvalDisc(MeshBuilder b, Vector3 centre, Vector3 normal, Vector3 wide, Vector3 tall,
                                    float halfWide, float halfTall, float thickness, int sides = 10)
    {
        normal = Vector3.Normalize(normal);
        var fb = new int[sides];
        var ff = new int[sides];
        for (int k = 0; k < sides; k++)
        {
            float ang = k * 2f * MathF.PI / sides;
            var offset = wide * (MathF.Cos(ang) * halfWide) + tall * (MathF.Sin(ang) * halfTall);
            fb[k] = b.Add(centre + normal * 0.001f + offset);
            ff[k] = b.Add(centre + normal * (0.001f + thickness) + offset);
        }
        int back = b.Add(centre + normal * 0.001f);
        int front = b.Add(centre + normal * (0.002f + thickness));
        for (int k = 0; k < sides; k++)
        {
            float mid = (k + 0.5f) * 2f * MathF.PI / sides;
            var radial = Vector3.Normalize(wide * (MathF.Cos(mid) * halfWide) + tall * (MathF.Sin(mid) * halfTall));
            b.Tri(front, ff[k], ff[(k + 1) % sides], normal);
            b.Quad(fb[k], fb[(k + 1) % sides], ff[(k + 1) % sides], ff[k], radial);
            b.Tri(back, fb[k], fb[(k + 1) % sides], -normal);
        }
    }

    private enum HandleKind { PushButton, PullUpFlap, FlushPaddle, Pull }

    private sealed record HandlePlan(HandleKind Kind, Finish Finish, float Length, float Height, float Depth, float DishLength,
                                     float DishHeight, bool Dish);

    // Placement constants for handles (Part B: centre near the rear edge of the door, just under the belt).
    private const float HandleLeadFromRear = 0.06f;
    private const float HandleBelowBeltEarly = 0.15f;
    private const float HandleBelowBeltEighty = 0.12f;
    private const float HandleBelowBeltNinety = 0.075f;

    private static HandlePlan HandleFor(Outline o)
    {
        string? kindOverride = o.Parts?.Handle?.ToLowerInvariant();
        string? finishOverride = o.Parts?.HandleFinish?.ToLowerInvariant();
        HandleKind kind = kindOverride switch
        {
            "push" or "button" or "push-button" => HandleKind.PushButton,
            "flap" => HandleKind.PullUpFlap,
            "paddle" or "flush" => HandleKind.FlushPaddle,
            "pull" => HandleKind.Pull,
            _ => o.Year switch
            {
                < 1970 => HandleKind.PushButton,
                < 1980 => HandleKind.PullUpFlap,
                < 1990 => HandleKind.FlushPaddle,
                _ => HandleKind.Pull,
            },
        };
        Finish finish = finishOverride switch
        {
            "chrome" => Finish.Chrome,
            "black" or "satin black" => Finish.Black,
            "body" or "body colour" or "body-color" => Finish.Body,
            _ => o.Year < 1980 ? Finish.Chrome : Finish.Body,
        };
        return kind switch
        {
            // 1960s-70s: chrome bar 120-160 mm long, 20-30 mm tall, projecting 25-40 mm, button 12-18 mm [S19][S20][S22];
            // the figures are the measured classic handle's rounded (178 x 20 x 35 mm, 32 mm projection) [S22].
            HandleKind.PushButton => new(kind, finish, 0.14f, 0.025f, 0.032f, 0f, 0f, false),
            // Pull-up flap 100-140 mm long on a 130-160 mm plate, projecting 25-40 mm (ESTIMATE).
            HandleKind.PullUpFlap => new(kind, finish, 0.12f, 0.022f, 0.030f, 0.15f, 0.04f, false),
            // 1980s flush paddle 150-180 mm long and 25-35 mm tall, nearly flush, with a finger recess (ESTIMATE).
            HandleKind.FlushPaddle => new(kind, finish, 0.165f, 0.030f, 0.008f, 0.19f, 0.060f, true),
            // 1990s pull: 130-180 mm long, 26 x 22 mm section [T29], finger recess 120-160 x 60-80 mm (ESTIMATE).
            _ => new(kind, finish, 0.150f, 0.026f, 0.022f, 0.16f, 0.070f, true),
        };
    }

    private static void AddHandles(Outline o, Fit fit, List<Piece> pieces)
    {
        var plan = HandleFor(o);
        float across = fit.Width / o.Width;
        int nDoors = o.Doors.Length;
        if (nDoors == 0) return;
        foreach (int side in new[] { -1, 1 })
            for (int d = 0; d < nDoors; d++)
            {
                var polygon = o.Doors[d];
                float sRear = polygon.Min(p => p.X), sFront = polygon.Max(p => p.X);
                int doorIndex = (side < 0 ? 0 : nDoors) + d;
                // The front door on each side is the one whose front edge is furthest forward.
                float bestFront = float.NegativeInfinity;
                for (int k = 0; k < nDoors; k++) bestFront = MathF.Max(bestFront, o.Doors[k].Max(p => p.X));
                bool front = sFront >= bestFront - 0.05f;

                float s = sRear + HandleLeadFromRear + plan.Length / 2f;
                float below = o.Year < 1980 ? HandleBelowBeltEarly : o.Year < 1990 ? HandleBelowBeltEighty : HandleBelowBeltNinety;
                float y = At(o.Belt, s) - below;
                float lo = polygon.Min(p => p.Y) + 0.08f, hi = polygon.Max(p => p.Y) - 0.08f;
                y = Math.Clamp(y, lo, hi);

                Vector3 p0 = SidePoint(o, fit, across, side, s, y);
                Vector3 normal = SideNormal(o, fit, across, side, s, y);
                Vector3 along = SideAlong(o, fit, across, side, s, y);
                Vector3 up = Vector3.UnitY;
                Slot finishSlot = plan.Finish switch
                {
                    Finish.Chrome => Slot.Chrome,
                    Finish.Black => Slot.Trim,
                    _ => Slot.Door,
                };

                var handle = new MeshBuilder();
                if (plan.Dish)
                {
                    var recess = new MeshBuilder();
                    AddSideDish(recess, p0, along, up, normal, plan.DishLength, plan.DishHeight, 0.008f, 0.006f, 0.001f);
                    recess.Into(pieces, Kind.HandleRecess, Slot.Trim, doorIndex, side);
                }
                else if (plan.Kind == HandleKind.PullUpFlap)
                {
                    // A plate about 130-160 mm long for the flap to sit on [S18].
                    AddRoundedBar(handle, p0, along, up, normal, plan.DishLength, plan.DishHeight, 0.006f, 0.002f, 8, 3.5f);
                }
                float baseOffset = plan.Dish ? 0.003f : 0.002f;
                AddRoundedBar(handle, p0, along, up, normal, plan.Length, plan.Height, plan.Depth, baseOffset, 8, 3.2f);
                if (plan.Kind == HandleKind.PushButton)
                {
                    // The push button at the rear end of the bar, 12-18 mm across [S19].
                    var buttonAt = p0 - along * (plan.Length / 2f - 0.022f) + normal * (baseOffset + plan.Depth);
                    AddOvalDisc(handle, buttonAt, normal, along, up, 0.0075f, 0.0075f, 0.006f, 8);
                }
                handle.Into(pieces, Kind.Handle, finishSlot, doorIndex, side);

                if (!front) continue;
                var lockCylinder = new MeshBuilder();
                bool onFace = o.Year >= 1990;
                var lockAt = p0 - along * (plan.Length * 0.30f)
                             + normal * (onFace ? baseOffset + plan.Depth : 0f)
                             + (onFace ? Vector3.Zero : -up * 0.045f);
                AddOvalDisc(lockCylinder, lockAt, normal, along, up, 0.008f, 0.008f, onFace ? 0.004f : 0.005f, 8);
                lockCylinder.Into(pieces, Kind.Lock, Slot.Chrome, doorIndex, side);
            }
    }

    private static Vector3 SideAlong(Outline o, Fit fit, float across, int side, float s, float y)
    {
        var a = SidePoint(o, fit, across, side, s - 0.04f, y);
        var b = SidePoint(o, fit, across, side, s + 0.04f, y);
        var t = b - a;
        return t.LengthSquared() > 1e-10f ? Vector3.Normalize(t) : Vector3.UnitZ;
    }

    private static void AddRoundedBar(MeshBuilder b, Vector3 centre, Vector3 along, Vector3 up, Vector3 outNormal,
                                      float length, float height, float depth, float baseOffset, int sides = 8, float power = 3f)
    {
        along = Vector3.Normalize(along);
        up = Vector3.Normalize(up);
        outNormal = Vector3.Normalize(outNormal);
        var rings = new List<(int[] At, float T)>();
        foreach (float t in new[] { -length / 2f, length / 2f })
        {
            var ring = new int[sides];
            for (int k = 0; k < sides; k++)
            {
                float ang = k * 2f * MathF.PI / sides;
                float c = MathF.Cos(ang), s = MathF.Sin(ang);
                float hu = MathF.Sign(c) * MathF.Pow(MathF.Abs(c), 2f / power) * height / 2f;
                float ho = MathF.Sign(s) * MathF.Pow(MathF.Abs(s), 2f / power) * depth / 2f + baseOffset + depth / 2f;
                ring[k] = b.Add(centre + along * t + up * hu + outNormal * ho);
            }
            rings.Add((ring, t));
        }
        for (int k = 0; k < sides; k++)
        {
            float mid = (k + 0.5f) * 2f * MathF.PI / sides;
            float c = MathF.Cos(mid), s = MathF.Sin(mid);
            var hint = up * c + outNormal * s;
            b.Quad(rings[0].At[k], rings[0].At[(k + 1) % sides], rings[1].At[(k + 1) % sides], rings[1].At[k], hint);
        }
        int capA = b.Add(centre - along * (length / 2f + 0.002f) + outNormal * (baseOffset + depth / 2f));
        int capB = b.Add(centre + along * (length / 2f + 0.002f) + outNormal * (baseOffset + depth / 2f));
        for (int k = 0; k < sides; k++)
        {
            b.Tri(capA, rings[0].At[k], rings[0].At[(k + 1) % sides], -along);
            b.Tri(capB, rings[1].At[k], rings[1].At[(k + 1) % sides], along);
        }
    }

    // A shallow finger pocket standing on the panel: its rim meets the skin and its floor sits a few mm inside the
    // rim (the loft is not cut), as a real dish would.
    private static void AddSideDish(MeshBuilder b, Vector3 centre, Vector3 along, Vector3 up, Vector3 normal,
                                    float length, float height, float rim, float rimHeight, float floorHeight)
    {
        along = Vector3.Normalize(along);
        up = Vector3.Normalize(up);
        normal = Vector3.Normalize(normal);
        float hl = length / 2f, hh = height / 2f;
        float innerL = MathF.Max(hl - rim, 0.01f), innerH = MathF.Max(hh - rim, 0.01f);
        float topL = MathF.Max(hl - rim * 0.25f, innerL + 0.002f), topH = MathF.Max(hh - rim * 0.25f, innerH + 0.002f);
        var outer = new int[4];
        var top = new int[4];
        var inner = new int[4];
        float[] sl = { -1f, 1f, 1f, -1f }, su = { -1f, -1f, 1f, 1f };
        for (int k = 0; k < 4; k++)
        {
            var edge = along * (sl[k] * hl) + up * (su[k] * hh);
            outer[k] = b.Add(centre + edge + normal * 0.001f);
            top[k] = b.Add(centre + along * (sl[k] * topL) + up * (su[k] * topH) + normal * rimHeight);
            inner[k] = b.Add(centre + along * (sl[k] * innerL) + up * (su[k] * innerH) + normal * floorHeight);
        }
        for (int k = 0; k < 4; k++)
        {
            int n = (k + 1) % 4;
            var sideHint = Vector3.Normalize(along * (sl[k] + sl[n]) + up * (su[k] + su[n]));
            b.Quad(outer[k], outer[n], top[n], top[k], sideHint + normal * 0.4f);
            b.Quad(top[k], top[n], inner[n], inner[k], normal);
        }
        b.Quad(inner[0], inner[1], inner[2], inner[3], normal);
    }

    private static (float S, float Y) FrontWindowAnchor(Outline o)
    {
        if (o.SideWindows.Length > 0)
        {
            Vector2[] best = o.SideWindows[0];
            float bestS = best.Max(p => p.X);
            foreach (var w in o.SideWindows.Skip(1))
            {
                float ws = w.Max(p => p.X);
                if (ws > bestS) { best = w; bestS = ws; }
            }
            float y = (best.Min(p => p.Y) + best.Max(p => p.Y)) * 0.5f;
            return (bestS - 0.12f, y);
        }
        float s = o.Windscreen.X - 0.15f;
        return (s, At(o.Belt, s) + 0.25f);
    }

    private static float WindowFrontS(Outline o, float fallback)
    {
        if (o.SideWindows.Length == 0) return fallback;
        float best = float.NegativeInfinity;
        foreach (var w in o.SideWindows) best = MathF.Max(best, w.Max(p => p.X));
        return best;
    }

    // A point on the body's side surface at (s, height) on the right (positive x) and mirrored for the left.
    internal static Vector3 SidePoint(Outline o, Fit fit, float across, int side, float s, float y)
    {
        float z = ZOf(o, fit, s);
        return new Vector3(side * SideX(o, s, z, fit, across, y), y, z);
    }

    internal static float SideX(Outline o, float s, float z, Fit fit, float across, float y)
    {
        var r = RightHalf(o, s, z, fit, across);
        for (int j = 3; j < 7; j++)
        {
            var a = r[j]; var b = r[j + 1];
            if (y >= MathF.Min(a.Y, b.Y) && y <= MathF.Max(a.Y, b.Y) && MathF.Abs(b.Y - a.Y) > 1e-5f)
                return a.X + (b.X - a.X) * (y - a.Y) / (b.Y - a.Y);
        }
        int best = 3;
        float bestGap = float.MaxValue;
        for (int j = 3; j <= 7; j++)
        {
            float gap = MathF.Min(MathF.Abs(r[j].Y - y), MathF.Abs(y - r[j].Y));
            if (gap < bestGap) { bestGap = gap; best = j; }
        }
        return r[best].X;
    }

    internal static Vector3 SideNormal(Outline o, Fit fit, float across, int side, float s, float y)
    {
        float ds = 0.03f, dy = 0.02f;
        var ps0 = SidePoint(o, fit, across, 1, s - ds, y);
        var ps1 = SidePoint(o, fit, across, 1, s + ds, y);
        var py0 = SidePoint(o, fit, across, 1, s, y - dy);
        var py1 = SidePoint(o, fit, across, 1, s, y + dy);
        var cross = Vector3.Cross(ps1 - ps0, py1 - py0);
        if (cross.LengthSquared() < 1e-12f) cross = Vector3.UnitX;
        cross = Vector3.Normalize(cross);
        if (cross.X * side < 0f) cross = -cross;
        return cross;
    }
}
