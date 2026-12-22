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
internal static partial class BodyParts
{
    internal enum Kind
    {
        MirrorHousing, MirrorGlass, MirrorStalk, Handle, HandleRecess, Lock,
        WindowSurround, DripRail, BeltMoulding, RockerMoulding, ArchLip,
        Plate, PlateFrame, PlateLamp, PlateLampLens, Wiper, Aerial, RoofRail,
        DoorGap, BonnetGap, BootGap, FuelFlapGap,
        LampBezel, LampLens, LampReflector, LampRecess,
        FritBand,
        GrilleBar, GrilleSurround, GrillePanel,
        BadgeBase, BadgeEnamel, Wordmark, WingBadgeBase, WingBadgeEnamel, BonnetOrnament,
        SeatCushion, SeatBack, HeadRestraint, HeadRestraintPost, SeatRunner,
        Dashboard, BinnacleHood, CentreStack, Console, Shifter, Vent, VentFrame, GloveLine,
        DoorCard, ArmRest, DoorPull, WindowCrank, SwitchPod,
        SteeringWheel, SteeringSpoke, SteeringHub, SteeringColumn,
        RearViewMirror, RearViewGlass, RearViewStem,
        Carpet, Headliner, ParcelShelf,
        SunVisor, WindshieldDivider, RoofMarker, GrabHandle, CabStep,
        FrameRail, FifthWheel, FifthWheelBracket, DeckPlate, FuelTank, TankStrap, AirTank, BatteryBox,
        ExhaustStack, AirCleaner, Gladhand, MudFlap, QuarterFender,
    }

    /// <summary>The pieces that fill a body's cabin from inside, rather than dressing its exterior.</summary>
    internal static bool IsCabin(Kind kind) => kind is >= Kind.SeatCushion and <= Kind.ParcelShelf;

    /// <summary>Whether a piece belongs to the tractor unit's own cab and chassis (docs/VEHICLE_FLEET.md step 9).</summary>
    internal static bool IsTruck(Kind kind) => kind >= Kind.SunVisor;

    /// <summary>One piece of a body's fittings in the body's frame, one material slot each, with the outward hint of
    /// each of its triangles for the test that checks it is wound out.</summary>
    internal sealed record Piece(Kind Kind, Slot Slot, int Door, int Side, MeshAsset Shape, Vector3[] Outward,
                                 float Width = 0f);

    /// <summary>What a body gains: the logical pieces for the tests, their shapes grouped by door and slot for the
    /// picture, and the triangles in all.</summary>
    internal sealed record Made(IReadOnlyList<Piece> Pieces, IReadOnlyList<MountedPart> Mounted, int Triangles);

    internal static Made Build(Outline o, Fit fit, IReadOnlyList<CarFittings.DoorPanel> doors, Make? make = null)
    {
        var pieces = new List<Piece>();
        AddMirrors(o, fit, doors, pieces);
        AddHandles(o, fit, pieces);
        AddTrim(o, fit, doors, pieces, make);
        AddPlates(o, fit, pieces);
        AddWipers(o, fit, pieces);
        AddAerial(o, fit, pieces);
        AddRoofRails(o, fit, pieces);
        AddGaps(o, fit, doors, pieces);
        AddLamps(o, fit, pieces);
        AddFrits(o, fit, pieces);
        if (make != null)
        {
            AddGrilles(o, fit, make, pieces);
            AddBadges(o, fit, make, pieces);
            if (make.Ornament) AddBonnetOrnament(o, fit, pieces);
        }
        if (o.Class == "truck") AddTruck(o, fit, pieces);
        AddCabin(o, fit, pieces);
        return new Made(pieces, Group(pieces), pieces.Sum(p => p.Shape.TriangleCount));
    }

    /// <summary>The cabin alone, for a baked body that has no loft of its own: the same seats, dash, console, cards,
    /// wheel, mirror, carpet and headliner fitted to <paramref name="o"/> at <paramref name="fit"/>.</summary>
    internal static Made BuildCabin(Outline o, Fit fit)
    {
        var pieces = new List<Piece>();
        AddCabin(o, fit, pieces);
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

        public void Into(List<Piece> pieces, Kind kind, Slot slot, int door, int side, float width = 0f)
        {
            if (I.Count == 0) return;
            pieces.Add(new Piece(kind, slot, door, side,
                new MeshAsset(V.ToArray(), I.ToArray(), new byte[I.Count / 3], closed: false, convex: false),
                Out.ToArray(), width));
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
    // The head stands on its stalk at the belt, not at the base: from a driver's eye about 0.15 m over the sill and
    // 0.45 m inboard, glass 0.1 m out and below the belt is behind the door. The stalk mirrors' glass straddles the
    // belt; the later housings, footed in the window's corner, stand just above it (ESTIMATE from that sightline).
    private const float MirrorHeadToBeltEarly = -0.02f;
    private const float MirrorHeadToBeltLate = 0.03f;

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
                (s, _) = FrontWindowAnchor(o);
                y = At(o.Belt, s) - 0.07f;
            }

            Vector3 p0 = SidePoint(o, fit, across, side, s, y);
            Vector3 normal = SideNormal(o, fit, across, side, s, y);
            Vector3 head = p0 + normal * plan.CentreOffset;
            if (!plan.Bus)
            {
                float rise = At(o.Belt, s) + (plan.Kind is MirrorKind.Round or MirrorKind.Bullet
                    ? MirrorHeadToBeltEarly : MirrorHeadToBeltLate) - y;
                head += Vector3.UnitY * MathF.Max(rise, 0f);
            }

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
                AddSideBase(stalk, o, fit, across, side, s, y, 0.05f, 0.03f, 0.012f);
                var start = p0 + normal * 0.006f;
                var end = head - side * e * (hw * 0.88f) - n * (plan.Depth * 0.22f);
                AddStalk(stalk, start, normal, end, 0.015f, 0.013f);
            }
            else
            {
                AddSideBase(stalk, o, fit, across, side, s, y, 0.055f, 0.045f, 0.012f);
                var start = p0 + normal * 0.006f;
                var end = head - side * e * (hw * 0.88f) - n * (plan.Depth * 0.2f);
                AddStalk(stalk, start, normal, end, 0.021f, 0.019f);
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

    // A stalk leaves its base square, then leans up to the head: one leaning tube would tip its end ring into the skin.
    private static void AddStalk(MeshBuilder b, Vector3 start, Vector3 normal, Vector3 end, float radiusA, float radiusC)
    {
        var elbow = start + normal * (radiusA + 0.01f);
        AddTube(b, start, elbow, radiusA, radiusA, 6);
        AddTube(b, elbow, end, radiusA, radiusC, 6);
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

    // A base plate that follows the side surface over its oval footprint, so it cannot sink on a curved wing or van
    // panel.
    private static void AddSideBase(MeshBuilder b, Outline o, Fit fit, float across, int side, float s, float y,
                                    float halfS, float halfY, float thickness, int sides = 8)
    {
        var centre = SidePoint(o, fit, across, side, s, y);
        var centreNormal = SideNormal(o, fit, across, side, s, y);
        var baser = new int[sides];
        var topr = new int[sides];
        for (int k = 0; k < sides; k++)
        {
            float ang = k * 2f * MathF.PI / sides;
            float ps = s + MathF.Cos(ang) * halfS, py = y + MathF.Sin(ang) * halfY;
            var p = SidePoint(o, fit, across, side, ps, py);
            var n = SideNormal(o, fit, across, side, ps, py);
            baser[k] = b.Add(p + n * 0.001f);
            topr[k] = b.Add(p + n * (0.001f + thickness));
        }
        int topCentre = b.Add(centre + centreNormal * (0.002f + thickness));
        for (int k = 0; k < sides; k++)
        {
            int next = (k + 1) % sides;
            var radial = Vector3.Normalize(b.V[topr[k]] - centre - centreNormal * thickness);
            b.Tri(topCentre, topr[k], topr[next], centreNormal);
            b.Quad(baser[k], baser[next], topr[next], topr[k], radial + centreNormal * 0.25f);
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

    private sealed record TrimPlan(Slot Window, Slot Drip, Slot Belt, Slot Rocker, Slot Arch, bool DripRail,
                                   bool RockerTrim);

    // Trim strip dimensions, m: Part B's estimates are 10-20 mm wide and 5-15 mm proud for the belt and window
    // surrounds, 10-20 mm wide and 15-25 mm tall for a drip rail, 40-80 mm tall for a rocker and 10-20 mm wide for
    // wheel-arch lips.
    private const float WindowTrimWidth = 0.014f, WindowTrimProud = 0.007f;
    private const float DripWidth = 0.020f, DripProud = 0.014f;
    private const float BeltWidth = 0.014f, BeltProud = 0.007f;
    private const float RockerWidth = 0.055f, RockerProud = 0.006f;
    private const float ArchWidth = 0.014f, ArchProud = 0.007f;

    private static TrimPlan TrimFor(Outline o, Make? make)
    {
        string? finish = o.Parts?.TrimFinish?.ToLowerInvariant();
        if (o.Parts?.Chrome == true) finish = "chrome";
        string? makeFinish = finish ?? make?.Trim(o.Year);
        Slot window = makeFinish switch
        {
            "chrome" => Slot.Chrome,
            "black" => Slot.Trim,
            "rubber" => Slot.Rubber,
            _ => o.Year < 1980 ? Slot.Chrome : o.Year < 1990 ? Slot.Trim : Slot.Rubber,
        };
        Slot drip = makeFinish switch
        {
            "chrome" => Slot.Chrome,
            "black" => Slot.Trim,
            "rubber" => Slot.Rubber,
            _ => o.Year < 1980 ? Slot.Chrome : Slot.Trim,
        };
        Slot belt = makeFinish switch
        {
            "chrome" => Slot.Chrome,
            "black" => Slot.Trim,
            "rubber" => Slot.Rubber,
            _ => o.Year < 1980 ? Slot.Chrome : o.Year < 1990 ? Slot.Trim : Slot.Rubber,
        };
        Slot rocker = finish == "black" ? Slot.Trim : Slot.Chrome;
        Slot arch = finish switch
        {
            "chrome" => Slot.Chrome,
            "black" => Slot.Trim,
            "rubber" => Slot.Rubber,
            _ => o.Year < 1980 ? Slot.Chrome : Slot.Trim,
        };
        bool old = o.Year < 1980;
        return new TrimPlan(window, drip, belt, rocker, arch, DripRail: o.Year < 1990, RockerTrim: old);
    }

    private static void AddTrim(Outline o, Fit fit, IReadOnlyList<CarFittings.DoorPanel> doors, List<Piece> pieces,
                                Make? make = null)
    {
        var plan = TrimFor(o, make);
        float across = fit.Width / o.Width;
        int nDoors = o.Doors.Length;

        // Side-window surrounds, on the door's glass when the window belongs to a door.
        foreach (int side in new[] { -1, 1 })
        {
            foreach (var window in o.SideWindows)
            {
                int owner = WindowDoorOwner(o, window, side, nDoors);
                var b = new MeshBuilder();
                var loop = new List<(Vector3 P, Vector3 N)>();
                for (int k = 0; k < window.Length; k++)
                {
                    var a = window[k]; var c = window[(k + 1) % window.Length];
                    float len = Vector2.Distance(a, c);
                    int steps = Math.Max(1, (int)MathF.Ceiling(len / 0.30f));
                    for (int j = 0; j < steps; j++)
                    {
                        var p = Vector2.Lerp(a, c, j / (float)steps);
                        // Keep the surround on the body's side even where a steep windscreen drops the body's top
                        // ahead of a window polygon's front edge.
                        float wsDrop = At(o.Top, o.Windscreen.X) - At(o.Top, o.Windscreen.Y);
                        float maxWindowS = wsDrop > 5f * (o.Windscreen.Y - o.Windscreen.X)
                            ? o.Windscreen.X - 0.005f
                            : o.Windscreen.Y - 0.06f;
                        float ps = MathF.Min(p.X, maxWindowS);
                        float z = ZOf(o, fit, ps);
                        var r = RightHalf(o, ps, z, fit, across);
                        float low = r[7].Y + 0.012f, high = MathF.Max(low + 0.01f, r[3].Y - 0.008f);
                        float py = Math.Clamp(p.Y, low, high);
                        loop.Add((SidePoint(o, fit, across, side, ps, py),
                                  SideNormal(o, fit, across, side, ps, py)));
                    }
                }
                AddStrip(b, loop, closed: true, WindowTrimWidth, WindowTrimProud);
                b.Into(pieces, Kind.WindowSurround, plan.Window, owner, side);
            }
        }

        // Windscreen and back-window surrounds on the crown.
        AddTopFrame(o, fit, across, o.Windscreen, plan.Window, pieces, Kind.WindowSurround);
        if (o.BackWindow.Y - o.BackWindow.X > 0.02f)
            AddTopFrame(o, fit, across, o.BackWindow, plan.Window, pieces, Kind.WindowSurround);

        // Drip rails above the doors on the 1960s to 1980s bodies.
        if (plan.DripRail && nDoors > 0)
        {
            float s0 = MathF.Max(o.Doors.Min(d => d.Min(p => p.X)), o.Roof.X);
            float s1 = MathF.Min(o.Doors.Max(d => d.Max(p => p.X)), o.Roof.Y);
            if (s1 - s0 > 0.05f)
                foreach (int side in new[] { -1, 1 })
                {
                    var b = new MeshBuilder();
                    var path = SideCurve(o, fit, across, side, s0 + 0.015f, s1 - 0.015f, s =>
                    {
                        float z = ZOf(o, fit, s);
                        var r = RightHalf(o, s, z, fit, across);
                        float y = r[3].Y - 0.012f;
                        return (y, SideNormal(o, fit, across, side, s, y));
                    });
                    AddStrip(b, path, closed: false, DripWidth, DripProud);
                    b.Into(pieces, Kind.DripRail, plan.Drip, -1, side);
                }
        }

        // Belt mouldings along the belt line.
        foreach (int side in new[] { -1, 1 })
        {
            float s0, s1;
            if (nDoors > 0)
            {
                s0 = o.Doors.Min(d => d.Min(p => p.X));
                s1 = o.Doors.Max(d => d.Max(p => p.X));
            }
            else if (o.SideWindows.Length > 0)
            {
                s0 = o.SideWindows.Min(w => w.Min(p => p.X));
                s1 = o.SideWindows.Max(w => w.Max(p => p.X));
            }
            else continue;
            var b = new MeshBuilder();
            var path = SideCurve(o, fit, across, side, s0 + 0.02f, s1 - 0.02f, s =>
            {
                float y = At(o.Belt, s) - 0.015f;
                return (y, SideNormal(o, fit, across, side, s, y));
            });
            AddStrip(b, path, closed: false, BeltWidth, BeltProud);
            b.Into(pieces, Kind.BeltMoulding, plan.Belt, -1, side);
        }

        // Rocker mouldings on the 1960s-70s bodies.
        if (plan.RockerTrim && nDoors > 0)
        {
            float s0 = o.Doors.Min(d => d.Min(p => p.X));
            float s1 = o.Doors.Max(d => d.Max(p => p.X));
            foreach (int side in new[] { -1, 1 })
            {
                var b = new MeshBuilder();
                var path = new List<(Vector3 P, Vector3 N)>();
                void Flush()
                {
                    if (path.Count > 1) AddStrip(b, path, closed: false, RockerWidth, RockerProud);
                    path.Clear();
                }
                int steps = Math.Max(2, (int)MathF.Ceiling((s1 - s0) / 0.12f));
                for (int i = 0; i <= steps; i++)
                {
                    float s = s0 + 0.02f + (s1 - s0 - 0.04f) * i / steps;
                    float y = At(o.Sill, s) + RockerWidth * 0.5f + 0.012f;
                    float z = ZOf(o, fit, s);
                    var r = RightHalf(o, s, z, fit, across);
                    if (y < r[7].Y + 0.004f || y > At(o.Belt, s) - 0.05f) { Flush(); continue; }
                    path.Add((SidePoint(o, fit, across, side, s, y), SideNormal(o, fit, across, side, s, y)));
                }
                Flush();
                b.Into(pieces, Kind.RockerMoulding, plan.Rocker, -1, side);
            }
        }

        // A narrow lip round every wheel arch: chrome on the 1960s and 70s, black trim on the later bodies.
        foreach (int side in new[] { -1, 1 })
            foreach (var axle in fit.AllAxles)
            {
                var b = new MeshBuilder();
                var run = new List<(Vector3 P, float S, float Y)>();
                float radius = axle.HubY + o.Arch;
                int steps = 16;
                void FlushArch()
                {
                    if (run.Count > 1)
                    {
                        var path = new List<(Vector3 P, Vector3 N)>(run.Count);
                        for (int i = 0; i < run.Count; i++)
                        {
                            var p = run[i].P;
                            var prev = run[Math.Max(i - 1, 0)].P;
                            var next = run[Math.Min(i + 1, run.Count - 1)].P;
                            var t = next - prev;
                            t = t.LengthSquared() > 1e-10f ? Vector3.Normalize(t) : Vector3.UnitZ;
                            float above = MathF.Min(run[i].Y + 0.02f, At(o.Belt, run[i].S) - 0.02f);
                            var up = SidePoint(o, fit, across, side, run[i].S, above) - p;
                            var n = Vector3.Cross(t, up);
                            if (n.LengthSquared() < 1e-10f) n = new Vector3(side, 0f, 0f);
                            n = Vector3.Normalize(n);
                            if (n.X * side < 0f) n = -n;
                            path.Add((p, n));
                        }
                        AddStrip(b, path, closed: false, ArchWidth, ArchProud);
                    }
                    run.Clear();
                }
                for (int i = 0; i <= steps; i++)
                {
                    float dz = -radius + 2f * radius * i / steps;
                    float z = axle.Z + dz;
                    float rise = MathF.Sqrt(MathF.Max(radius * radius - dz * dz, 0f));
                    float archY = axle.HubY + rise;
                    float s = SOfZ(o, fit, z);
                    float sill = At(o.Sill, s);
                    if (MathF.Abs(dz) > radius - 0.03f || archY <= sill + 0.02f) { FlushArch(); continue; }
                    var r = RightHalf(o, s, z, fit, across);
                    run.Add((new Vector3(side * r[7].X, r[7].Y, z), s, r[7].Y));
                }
                FlushArch();
                b.Into(pieces, Kind.ArchLip, plan.Arch, -1, side, ArchWidth);
            }
    }

    private static int WindowDoorOwner(Outline o, Vector2[] window, int side, int nDoors)
    {
        if (nDoors == 0) return -1;
        float w0 = window.Min(p => p.X), w1 = window.Max(p => p.X);
        float best = 0f;
        int owner = -1;
        for (int d = 0; d < nDoors; d++)
        {
            float d0 = o.Doors[d].Min(p => p.X), d1 = o.Doors[d].Max(p => p.X);
            float overlap = MathF.Min(w1, d1) - MathF.Max(w0, d0);
            if (overlap > best && overlap >= 0.5f * (w1 - w0))
            {
                best = overlap;
                owner = (side < 0 ? 0 : nDoors) + d;
            }
        }
        return owner;
    }

    private static List<(Vector3 P, Vector3 N)> SideCurve(Outline o, Fit fit, float across, int side, float s0, float s1,
                                                          Func<float, (float Y, Vector3 N)> at)
    {
        var path = new List<(Vector3 P, Vector3 N)>();
        int steps = Math.Max(2, (int)MathF.Ceiling((s1 - s0) / 0.14f));
        for (int i = 0; i <= steps; i++)
        {
            float s = s0 + (s1 - s0) * i / steps;
            var (y, n) = at(s);
            path.Add((SidePoint(o, fit, across, side, s, y), n));
        }
        return path;
    }

    private static void AddTopFrame(Outline o, Fit fit, float across, Vector2 range, Slot slot, List<Piece> pieces, Kind kind)
    {
        float s0 = range.X + 0.008f, s1 = range.Y - 0.008f;
        if (s1 - s0 < 0.02f) return;
        var loop = new List<(Vector3 P, Vector3 N)>();
        // Rear edge across the crown, right side edge, front edge back, left side edge.
        void Across(float s, bool fromLeft)
        {
            float half = TopHalf(o, s, across) * 0.98f;
            int steps = Math.Max(2, (int)MathF.Ceiling(2f * half / 0.16f));
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)steps;
                float x = fromLeft ? -half + 2f * half * t : half - 2f * half * t;
                loop.Add((TopPoint(o, fit, across, s, x), TopNormal(o, fit, across, s, x)));
            }
        }
        void Along(float sFrom, float sTo, float sideX)
        {
            int steps = Math.Max(2, (int)MathF.Ceiling((sTo - sFrom) / 0.16f));
            for (int i = 0; i < steps; i++)
            {
                float s = sFrom + (sTo - sFrom) * i / steps;
                float x = TopHalf(o, s, across) * 0.98f * sideX;
                loop.Add((TopPoint(o, fit, across, s, x), TopNormal(o, fit, across, s, x)));
            }
        }
        Across(s0, fromLeft: true);
        Along(s0, s1, 1f);
        Across(s1, fromLeft: false);
        Along(s1, s0, -1f);
        var b = new MeshBuilder();
        AddStrip(b, loop, closed: true, WindowTrimWidth, WindowTrimProud);
        b.Into(pieces, kind, slot, -1, 0);
    }

    private static float TopHalf(Outline o, float s, float across) => MathF.Max(At(o.TopHalf, s) * across, 0.05f);

    private static Vector3 TopPoint(Outline o, Fit fit, float across, float s, float x)
    {
        float top = At(o.Top, s), belt = At(o.Belt, s), rail = MathF.Max(top - o.Camber, belt);
        top = MathF.Max(top, rail);
        float topHalf = TopHalf(o, s, across);
        float stripeOut = MathF.Min(StripeOut, topHalf - 0.05f), stripeIn = MathF.Min(StripeIn, stripeOut - 0.01f);
        float Crown(float xx) => top - (top - rail) * (xx / topHalf) * (xx / topHalf);
        float ax = MathF.Abs(x);
        float y;
        if (ax <= stripeIn) y = top - (top - rail) * (ax / topHalf) * (ax / topHalf);
        else if (ax <= stripeOut) y = Crown(stripeIn) + (Crown(stripeOut) - Crown(stripeIn)) * (ax - stripeIn) / MathF.Max(stripeOut - stripeIn, 1e-4f);
        else y = Crown(stripeOut) + (rail - Crown(stripeOut)) * (ax - stripeOut) / MathF.Max(topHalf - stripeOut, 1e-4f);
        return new Vector3(x, y, ZOf(o, fit, s));
    }

    private static Vector3 TopNormal(Outline o, Fit fit, float across, float s, float x)
    {
        float ds = 0.04f, dx = 0.04f;
        var p0 = TopPoint(o, fit, across, MathF.Max(s - ds, o.RearTip), x);
        var p1 = TopPoint(o, fit, across, MathF.Min(s + ds, o.FrontTip), x);
        var q0 = TopPoint(o, fit, across, s, x - dx);
        var q1 = TopPoint(o, fit, across, s, x + dx);
        var n = Vector3.Cross(p1 - p0, q1 - q0);
        if (n.LengthSquared() < 1e-12f) n = Vector3.UnitY;
        n = Vector3.Normalize(n);
        if (n.Y < 0f) n = -n;
        return n;
    }

    internal static float SOfZ(Outline o, Fit fit, float z)
    {
        float half = fit.Length * 0.5f, zr = fit.Rear.Z, zf = fit.Front.Z;
        if (z < zr) return (z - zr) * -o.RearTip / MathF.Max(zr + half, 1e-4f);
        if (z <= zf) return (z - zr) * o.Wheelbase / MathF.Max(zf - zr, 1e-4f);
        return o.Wheelbase + (z - zf) * (o.FrontTip - o.Wheelbase) / MathF.Max(half - zf, 1e-4f);
    }

    private static void AddStrip(MeshBuilder b, IReadOnlyList<(Vector3 P, Vector3 N)> path, bool closed, float width, float proud)
    {
        if (path.Count < 2) return;
        float[] u = { -0.5f, 0f, 0.5f };
        float[] v = { 0f, 1f, 0f };
        const int Across = 3;
        int n = path.Count;
        var tangents = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            Vector3 prev, next;
            if (closed)
            {
                prev = path[(i - 1 + n) % n].P; next = path[(i + 1) % n].P;
            }
            else
            {
                prev = path[Math.Max(i - 1, 0)].P; next = path[Math.Min(i + 1, n - 1)].P;
            }
            var t = next - prev;
            tangents[i] = t.LengthSquared() > 1e-10f ? Vector3.Normalize(t) : Vector3.UnitZ;
        }
        var rings = new int[n][];
        var normals = new Vector3[n];
        var bins = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            var nn = Vector3.Normalize(path[i].N);
            var uAxis = Vector3.Cross(nn, tangents[i]);
            if (uAxis.LengthSquared() < 1e-8f) uAxis = Vector3.Cross(Vector3.UnitY, tangents[i]);
            uAxis = uAxis.LengthSquared() > 1e-8f ? Vector3.Normalize(uAxis) : Vector3.UnitX;
            normals[i] = nn;
            bins[i] = uAxis;
            rings[i] = new int[Across];
            for (int k = 0; k < Across; k++)
                rings[i][k] = b.Add(path[i].P + nn * (0.001f + v[k] * proud) + uAxis * (u[k] * width));
        }
        int segments = closed ? n : n - 1;
        for (int i = 0; i < segments; i++)
        {
            int j = (i + 1) % n;
            for (int k = 0; k < Across - 1; k++)
            {
                var sideSign = k == 0 ? -1f : k == Across - 2 ? 1f : 0f;
                var hint = sideSign == 0f
                    ? Vector3.Normalize(normals[i] + normals[j])
                    : Vector3.Normalize(normals[i] + normals[j] + (bins[i] + bins[j]) * sideSign * 0.8f);
                b.Quad(rings[i][k], rings[i][k + 1], rings[j][k + 1], rings[j][k], hint);
            }
        }
        if (!closed)
        {
            int start = b.Add(path[0].P + normals[0] * (0.001f + proud * 0.5f));
            int end = b.Add(path[n - 1].P + normals[n - 1] * (0.001f + proud * 0.5f));
            for (int k = 0; k < Across - 1; k++)
            {
                b.Tri(start, rings[0][k], rings[0][k + 1], -tangents[0]);
                b.Tri(end, rings[n - 1][k], rings[n - 1][k + 1], tangents[n - 1]);
            }
        }
    }

    // US plate 12 x 6 in = 0.3048 x 0.1524 m [S49][T21][T22]; frame rim 12 mm, plate face set 4 mm out of the
    // bumper/panel and 8 mm below the rim (ESTIMATE), lamp 80 x 28 x 20 mm above the rear plate (ESTIMATE).
    private const float PlateWidth = 0.3048f, PlateHeight = 0.1524f;
    private const float PlateRim = 0.012f, PlateRimProud = 0.012f, PlateFaceProud = 0.004f;
    private const float PlateLampWidth = 0.080f, PlateLampHeight = 0.028f, PlateLampProud = 0.022f;

    private static void AddPlates(Outline o, Fit fit, List<Piece> pieces)
    {
        float half = fit.Length * 0.5f;
        foreach (bool front in new[] { true, false })
        {
            string end = front ? "front" : "rear";
            float outSign = front ? 1f : -1f;
            float tipS = front ? o.FrontTip : o.RearTip;
            FitEnd(o, fit, end, out var bumper, out float bumperProud, out float bumperY);
            float zSurf = outSign * (half + (bumper ? bumperProud : 0f));
            float y;
            if (bumper) y = bumperY;
            else
            {
                float sill = At(o.Sill, tipS);
                y = MathF.Min(sill + 0.17f, At(o.Belt, tipS) - 0.06f);
            }
            Vector3 Point(float x, float up, float proud) => new(x, y + up, zSurf + outSign * proud);
            Vector3 normal = new(0f, 0f, outSign);
            float hw = PlateWidth / 2f, hh = PlateHeight / 2f;

            var face = new MeshBuilder();
            int[] f = new int[4];
            float[] sx = { -1f, 1f, 1f, -1f }, sy = { -1f, -1f, 1f, 1f };
            for (int k = 0; k < 4; k++)
                f[k] = face.Add(Point(sx[k] * hw, sy[k] * hh, PlateFaceProud));
            face.Quad(f[0], f[1], f[2], f[3], normal);
            face.Into(pieces, Kind.Plate, Slot.Plate, -1, 0);

            var frame = new MeshBuilder();
            var outer = new int[4];
            var top = new int[4];
            var inner = new int[4];
            var plateEdge = new int[4];
            for (int k = 0; k < 4; k++)
            {
                outer[k] = frame.Add(Point(sx[k] * (hw + PlateRim), sy[k] * (hh + PlateRim), 0.001f));
                top[k] = frame.Add(Point(sx[k] * (hw + PlateRim - 0.002f), sy[k] * (hh + PlateRim - 0.002f), PlateRimProud));
                inner[k] = frame.Add(Point(sx[k] * hw, sy[k] * hh, PlateRimProud));
                plateEdge[k] = frame.Add(Point(sx[k] * hw, sy[k] * hh, PlateFaceProud));
            }
            for (int k = 0; k < 4; k++)
            {
                int n = (k + 1) % 4;
                var radial = Vector3.Normalize(new Vector3(sx[k] + sx[n], sy[k] + sy[n], 0f));
                frame.Quad(outer[k], outer[n], top[n], top[k], radial);
                frame.Quad(top[k], top[n], inner[n], inner[k], normal);
                frame.Quad(inner[k], inner[n], plateEdge[n], plateEdge[k], -radial + normal * 0.2f);
            }
            frame.Into(pieces, Kind.PlateFrame, Slot.Trim, -1, 0);

            if (front) continue;
            // A small lamp above the rear plate: a Trim housing with a Plate lens, in the fittings for the night
            // picture to light later.
            float lampBottom = hh + PlateRim + 0.006f;
            float lampTop = lampBottom + PlateLampHeight;
            var housing = new MeshBuilder();
            AddAxisBox(housing, Point(-PlateLampWidth / 2f, lampBottom, 0.002f),
                       Point(PlateLampWidth / 2f, lampTop, PlateLampProud));
            housing.Into(pieces, Kind.PlateLamp, Slot.Trim, -1, 0);
            var lens = new MeshBuilder();
            float lz = PlateLampProud + 0.001f;
            int[] l = new int[4];
            l[0] = lens.Add(Point(-0.0225f, lampBottom + 0.007f, lz));
            l[1] = lens.Add(Point(0.0225f, lampBottom + 0.007f, lz));
            l[2] = lens.Add(Point(0.0225f, lampBottom + 0.021f, lz));
            l[3] = lens.Add(Point(-0.0225f, lampBottom + 0.021f, lz));
            lens.Quad(l[0], l[1], l[2], l[3], normal);
            lens.Into(pieces, Kind.PlateLampLens, Slot.Plate, -1, 0);
        }
    }

    private static void FitEnd(Outline o, Fit fit, string end, out bool found, out float proud, out float midY)
    {
        found = false; proud = 0f; midY = 0f;
        foreach (var f in o.Fittings)
        {
            if (f.Slot != Slot.Bumper || f.End != end) continue;
            found = true;
            proud = f.Proud;
            midY = (f.Y.X + f.Y.Y) * 0.5f;
            return;
        }
    }

    private static void AddAxisBox(MeshBuilder b, Vector3 a, Vector3 c)
    {
        var min = Vector3.Min(a, c);
        var max = Vector3.Max(a, c);
        int v000 = b.Add(new(min.X, min.Y, min.Z)), v100 = b.Add(new(max.X, min.Y, min.Z));
        int v010 = b.Add(new(min.X, max.Y, min.Z)), v110 = b.Add(new(max.X, max.Y, min.Z));
        int v001 = b.Add(new(min.X, min.Y, max.Z)), v101 = b.Add(new(max.X, min.Y, max.Z));
        int v011 = b.Add(new(min.X, max.Y, max.Z)), v111 = b.Add(new(max.X, max.Y, max.Z));
        b.Quad(v001, v101, v111, v011, Vector3.UnitZ);
        b.Quad(v000, v010, v110, v100, -Vector3.UnitZ);
        b.Quad(v100, v110, v111, v101, Vector3.UnitX);
        b.Quad(v000, v001, v011, v010, -Vector3.UnitX);
        b.Quad(v010, v011, v111, v110, Vector3.UnitY);
        b.Quad(v000, v100, v101, v001, -Vector3.UnitY);
    }

    // Wipers: Part B gives their colour and parking, not their dimensions, so the blade (0.32-0.70 m) and arm
    // lengths are ESTIMATES scaled to the windscreen's own half-width; they park along the foot at 5.5 cm.
    private static void AddWipers(Outline o, Fit fit, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        float sBlade = o.Windscreen.Y - 0.055f;
        float sPivot = o.Windscreen.Y - 0.025f;
        float half = TopHalf(o, sBlade, across) * 0.90f;
        float bladeLen = Math.Clamp(half * 0.55f, 0.32f, 0.75f);
        float inner = 0.14f;
        if (inner + bladeLen > half) bladeLen = MathF.Max(0.12f, half - inner);
        foreach (int side in new[] { -1, 1 })
        {
            var b = new MeshBuilder();
            float xIn = side * inner;
            float xOut = side * (inner + bladeLen);
            var pivot = TopPoint(o, fit, across, sPivot, side * 0.13f);
            var pNormal = TopNormal(o, fit, across, sPivot, side * 0.13f);
            var armTip = TopPoint(o, fit, across, sBlade, side * (inner + bladeLen * 0.45f));
            var tNormal = TopNormal(o, fit, across, sBlade, side * (inner + bladeLen * 0.45f));
            var pWide = Vector3.Normalize(Vector3.UnitX - pNormal * pNormal.X);
            var pTall = Vector3.Cross(pNormal, pWide);
            AddOvalDisc(b, pivot, pNormal, pWide, pTall, 0.013f, 0.013f, 0.010f, 8);
            AddTube(b, pivot + pNormal * 0.008f, armTip + tNormal * 0.012f, 0.006f, 0.005f, 6);
            var path = new List<(Vector3 P, Vector3 N)>();
            int steps = Math.Max(2, (int)MathF.Ceiling(bladeLen / 0.09f));
            for (int i = 0; i <= steps; i++)
            {
                float x = xIn + (xOut - xIn) * i / steps;
                path.Add((TopPoint(o, fit, across, sBlade, x), TopNormal(o, fit, across, sBlade, x)));
            }
            AddStrip(b, path, closed: false, 0.018f, 0.013f);
            b.Into(pieces, Kind.Wiper, Slot.Trim, -1, side);
        }
    }

    // Aerial: a chrome-base mast on the front right wing [S48], 0.7-1.0 m tall (ESTIMATE 0.85 m); none on 1990s
    // bodies unless the JSON says aerial is true.
    private const float AerialHeight = 0.85f;
    private const float AerialCowlBack = 0.35f;

    private static void AddAerial(Outline o, Fit fit, List<Piece> pieces)
    {
        bool has = o.Parts?.Aerial ?? o.Year < 1990;
        if (!has) return;
        float across = fit.Width / o.Width;
        float s = MathF.Min(o.Windscreen.Y + AerialCowlBack, o.Wheelbase - 0.15f);
        float topHalf = TopHalf(o, s, across);
        float x = topHalf * 0.68f;
        var baseAt = TopPoint(o, fit, across, s, x);
        var normal = TopNormal(o, fit, across, s, x);
        var b = new MeshBuilder();
        AddTube(b, baseAt - normal * 0.002f, baseAt + normal * 0.030f, 0.018f, 0.010f, 8);
        AddTube(b, baseAt + normal * 0.028f, baseAt + normal * 0.028f + Vector3.UnitY * AerialHeight, 0.005f, 0.0025f, 8);
        b.Into(pieces, Kind.Aerial, Slot.Chrome, -1, 1);
    }

    // A wagon's roof rack: two longitudinal rails standing 40 mm over the roof, 40 mm wide, 90 % of the roof's
    // half-width out from the centre line and set in from the roof's ends (ESTIMATE from Part A section 3).
    private const float RoofRailWidth = 0.04f, RoofRailHeight = 0.04f, RoofRailOut = 0.90f;

    private static void AddRoofRails(Outline o, Fit fit, List<Piece> pieces)
    {
        if (o.Parts?.RoofRack != true) return;
        float across = fit.Width / o.Width;
        float s0 = o.Roof.X + 0.07f, s1 = o.Roof.Y - 0.15f;
        if (s1 - s0 < 0.2f) return;
        foreach (int side in new[] { -1, 1 })
        {
            var b = new MeshBuilder();
            var path = new List<(Vector3 P, Vector3 N)>();
            int steps = Math.Max(2, (int)MathF.Ceiling((s1 - s0) / 0.15f));
            for (int i = 0; i <= steps; i++)
            {
                float s = s0 + (s1 - s0) * i / steps;
                float x = side * TopHalf(o, s, across) * RoofRailOut;
                path.Add((TopPoint(o, fit, across, s, x), TopNormal(o, fit, across, s, x)));
            }
            AddStrip(b, path, closed: false, RoofRailWidth, RoofRailHeight);
            b.Into(pieces, Kind.RoofRail, Slot.Chrome, -1, side);
        }
    }

    // Recessed lamps: each opening in the end cap is a dark pocket with a lens a few millimetres behind the body's
    // end and a reflector a few centimetres behind the lens, framed by a chrome bezel before 1987 and a body-colour
    // bezel from 1987 on. The 1990s rounded ends sweep the lens back toward its outer edge with the plan curve.
    private const float LensDepthEarly = 0.012f, ReflectorDepthEarly = 0.036f;
    private const float LensDepthLate = 0.008f, ReflectorDepthLate = 0.032f;
    private const float BezelWidthEarly = 0.018f, BezelProudEarly = 0.006f;
    private const float BezelWidthLate = 0.012f, BezelProudLate = 0.002f;

    private static void AddLamps(Outline o, Fit fit, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        foreach (var face in LampFaces(o, fit))
        {
            bool early = o.Year < 1987;
            float ladder = early ? LensDepthEarly : LensDepthLate;
            float reflectorDepth = early ? ReflectorDepthEarly : ReflectorDepthLate;
            float bezelWidth = early ? BezelWidthEarly : BezelWidthLate;
            float bezelProud = early ? BezelProudEarly : BezelProudLate;
            float sign = face.Front ? 1f : -1f;
            float sTip = face.Front ? o.FrontTip : o.RearTip;
            float zTip = ZOf(o, fit, sTip);
            float x0 = face.X0, x1 = face.X1, y0 = face.Y0, y1 = face.Y1;

            float ZLens(float x) => zTip - sign * (ladder + LampSag(o, fit, across, face, x));
            float ZBack(float x) => zTip - sign * (reflectorDepth + LampSag(o, fit, across, face, x));

            // Lens and reflector, each a swept sheet over columns across the opening.
            const int Columns = 4;
            var lens = new MeshBuilder();
            var reflector = new MeshBuilder();
            for (int c = 0; c < Columns; c++)
            {
                float xa = x0 + (x1 - x0) * c / Columns, xb = x0 + (x1 - x0) * (c + 1) / Columns;
                var l00 = new Vector3(xa, y0, ZLens(xa)); var l10 = new Vector3(xb, y0, ZLens(xb));
                var l11 = new Vector3(xb, y1, ZLens(xb)); var l01 = new Vector3(xa, y1, ZLens(xa));
                var n = new Vector3(0f, 0f, sign);
                int a = lens.Add(l00), b = lens.Add(l10), c2 = lens.Add(l11), d = lens.Add(l01);
                lens.Quad(a, b, c2, d, n);
                var r00 = new Vector3(xa, y0, ZBack(xa)); var r10 = new Vector3(xb, y0, ZBack(xb));
                var r11 = new Vector3(xb, y1, ZBack(xb)); var r01 = new Vector3(xa, y1, ZBack(xa));
                int ra = reflector.Add(r00), rb = reflector.Add(r10), rc = reflector.Add(r11), rd = reflector.Add(r01);
                reflector.Quad(ra, rb, rc, rd, n);
            }
            lens.Into(pieces, Kind.LampLens, face.Slot, -1, face.Side);
            reflector.Into(pieces, Kind.LampReflector, Slot.Chrome, -1, face.Side);

            // The pocket walls from the opening's rim in the end face down to the reflector.
            var pocket = new MeshBuilder();
            for (int c = 0; c < Columns; c++)
            {
                float xa = x0 + (x1 - x0) * c / Columns, xb = x0 + (x1 - x0) * (c + 1) / Columns;
                void Wall(Vector3 a0, Vector3 a1, Vector3 b1, Vector3 b0, Vector3 hint)
                {
                    int ia = pocket.Add(a0), ib = pocket.Add(a1), ic = pocket.Add(b1), id = pocket.Add(b0);
                    pocket.Quad(ia, ib, ic, id, hint);
                }
                Wall(new Vector3(xa, y1, zTip), new Vector3(xb, y1, zTip),
                     new Vector3(xb, y1, ZBack(xb)), new Vector3(xa, y1, ZBack(xa)), new Vector3(0f, -1f, 0f));
                Wall(new Vector3(xa, y0, zTip), new Vector3(xb, y0, zTip),
                     new Vector3(xb, y0, ZBack(xb)), new Vector3(xa, y0, ZBack(xa)), new Vector3(0f, 1f, 0f));
            }
            void SideWall(float x, float hintX)
            {
                var a = new Vector3(x, y0, zTip); var b = new Vector3(x, y1, zTip);
                var c = new Vector3(x, y1, ZBack(x)); var d = new Vector3(x, y0, ZBack(x));
                int ia = pocket.Add(a), ib = pocket.Add(b), ic = pocket.Add(c), id = pocket.Add(d);
                pocket.Quad(ia, ib, ic, id, new Vector3(hintX, 0f, 0f));
            }
            SideWall(x0, 1f);
            SideWall(x1, -1f);
            pocket.Into(pieces, Kind.LampRecess, Slot.Trim, -1, face.Side);

            // The bezel frame standing on the end face round the opening.
            float sEndTop = At(o.Top, sTip), sEndBelt = At(o.Belt, sTip);
            var end = RightHalf(o, sTip, zTip, fit, across);
            float topLimit = MathF.Max(end[0].Y, MathF.Max(sEndTop, sEndBelt)) - 0.004f;
            float bottomLimit = end[7].Y + 0.004f;
            float yT = MathF.Min(y1 + bezelWidth, topLimit);
            float yB = MathF.Max(y0 - bezelWidth, bottomLimit);
            if (yT <= y1 + 0.002f) yT = y1 + 0.002f;
            if (yB >= y0 - 0.002f) yB = y0 - 0.002f;
            float wLimit = MathF.Min(EndHalfWidth(o, fit, across, sTip, yT), EndHalfWidth(o, fit, across, sTip, yB)) - 0.004f;
            float xLo = MathF.Max(x0 - bezelWidth, -MathF.Max(wLimit, 0.02f));
            float xRo = MathF.Min(x1 + bezelWidth, MathF.Max(wLimit, 0.02f));
            if (xRo <= x1 + 0.002f) xRo = x1 + 0.002f;
            if (xLo >= x0 - 0.002f) xLo = x0 - 0.002f;
            float zFront = zTip + sign * bezelProud;
            var bezel = new MeshBuilder();
            rect(bezel, x0, x1, y0, y1, xLo, xRo, yB, yT, zFront, zTip, sign, face.Side);
            bezel.Into(pieces, Kind.LampBezel, early ? Slot.Chrome : Slot.Panel, -1, face.Side);
        }

        static void rect(MeshBuilder b, float ix0, float ix1, float iy0, float iy1,
                         float ox0, float ox1, float oy0, float oy1, float zF, float zB, float sign, int side)
        {
            Vector3 P(float x, float y, float z) => new(x, y, z);
            // Front ring, outer walls and inner walls, each side its own quad.
            void Q(Vector3 a, Vector3 c, Vector3 d, Vector3 e, Vector3 hint)
            {
                int ia = b.Add(a), ic = b.Add(c), id = b.Add(d), ie = b.Add(e);
                b.Quad(ia, ic, id, ie, hint);
            }
            var zHint = new Vector3(0f, 0f, sign);
            // Top and bottom bars.
            Q(P(ox0, oy1, zF), P(ox1, oy1, zF), P(ix1, iy1, zF), P(ix0, iy1, zF), zHint);
            Q(P(ox0, oy0, zF), P(ox1, oy0, zF), P(ix1, iy0, zF), P(ix0, iy0, zF), zHint);
            Q(P(ox0, oy0, zF), P(ox0, oy1, zF), P(ix0, iy1, zF), P(ix0, iy0, zF), zHint);
            Q(P(ox1, oy0, zF), P(ox1, oy1, zF), P(ix1, iy1, zF), P(ix1, iy0, zF), zHint);
            // Outer sides down to the panel.
            Q(P(ox0, oy1, zF), P(ox1, oy1, zF), P(ox1, oy1, zB), P(ox0, oy1, zB), new Vector3(0f, 1f, 0f));
            Q(P(ox0, oy0, zF), P(ox1, oy0, zF), P(ox1, oy0, zB), P(ox0, oy0, zB), new Vector3(0f, -1f, 0f));
            Q(P(ox0, oy0, zF), P(ox0, oy1, zF), P(ox0, oy1, zB), P(ox0, oy0, zB), new Vector3(-1f, 0f, 0f));
            Q(P(ox1, oy0, zF), P(ox1, oy1, zF), P(ox1, oy1, zB), P(ox1, oy0, zB), new Vector3(1f, 0f, 0f));
            // Inner sides from the front down into the opening.
            Q(P(ix0, iy1, zF), P(ix1, iy1, zF), P(ix1, iy1, zB), P(ix0, iy1, zB), new Vector3(0f, -1f, 0f));
            Q(P(ix0, iy0, zF), P(ix1, iy0, zF), P(ix1, iy0, zB), P(ix0, iy0, zB), new Vector3(0f, 1f, 0f));
            Q(P(ix0, iy0, zF), P(ix0, iy1, zF), P(ix0, iy1, zB), P(ix0, iy0, zB), new Vector3(1f, 0f, 0f));
            Q(P(ix1, iy0, zF), P(ix1, iy1, zF), P(ix1, iy1, zB), P(ix1, iy0, zB), new Vector3(-1f, 0f, 0f));
        }
    }

    private static float LampSag(Outline o, Fit fit, float across, LampFace face, float x)
    {
        if (o.Year < 1990) return 0f;
        float sign = face.Front ? 1f : -1f;
        float sTip = face.Front ? o.FrontTip : o.RearTip;
        float zTip = ZOf(o, fit, sTip);
        float yMid = (face.Y0 + face.Y1) * 0.5f;
        float wTip = EndHalfWidth(o, fit, across, sTip, yMid);
        float sBack = SOfZ(o, fit, zTip - sign * 0.04f);
        float wBack = EndHalfWidth(o, fit, across, sBack, yMid);
        float extra = MathF.Max(0f, wBack - wTip);
        if (extra < 0.01f) return 0f;
        float a0 = MathF.Min(MathF.Abs(face.X0), MathF.Abs(face.X1));
        float a1 = MathF.Max(MathF.Abs(face.X0), MathF.Abs(face.X1));
        if (a1 - a0 < 1e-4f) return 0f;
        float t = Math.Clamp((MathF.Abs(x) - a0) / (a1 - a0), 0f, 1f);
        return MathF.Min(extra * 0.6f, 0.03f) * t * t;
    }

    private static float EndHalfWidth(Outline o, Fit fit, float across, float s, float y)
    {
        float z = ZOf(o, fit, s);
        var right = RightHalf(o, s, z, fit, across);
        float best = 0f;
        for (int i = 0; i < right.Length - 1; i++)
        {
            var a = right[i]; var c = right[i + 1];
            if (MathF.Abs(c.Y - a.Y) < 1e-5f || y < MathF.Min(a.Y, c.Y) || y > MathF.Max(a.Y, c.Y)) continue;
            float t = (y - a.Y) / (c.Y - a.Y);
            best = MathF.Max(best, a.X + (c.X - a.X) * t);
        }
        if (best > 0f) return best;
        float nearest = float.MaxValue;
        for (int i = 0; i <= 7 && i < right.Length; i++)
        {
            float d = MathF.Abs(right[i].Y - y);
            if (d < nearest) { nearest = d; best = right[i].X; }
        }
        return best;
    }

    // The grille of a make: bars or a lattice in the opening the body already names in its Grille fitting, standing
    // proud of the dark grille box, inside a surround frame in the make's surround finish. The bar count and depth
    // come from the make's data; the bar thickness is squeezed to the opening's size so every body's own grille fits.
    private static void AddGrilles(Outline o, Fit fit, Make make, List<Piece> pieces)
    {
        Fitting? grille = null;
        foreach (var f in o.Fittings)
            if (f.Slot == Slot.Grille && f.End == "front") { grille = f; break; }
        if (grille is not { } g) return;
        float across = fit.Width / o.Width, half = fit.Length * 0.5f;
        float x0 = g.X.X * across + 0.0005f, x1 = g.X.Y * across - 0.0005f;
        float y0 = g.Y.X + 0.0005f, y1 = g.Y.Y - 0.0005f;
        float w = x1 - x0, h = y1 - y0;
        if (w <= 0.01f || h <= 0.01f) return;
        float zFace = half + g.Proud, depth = make.GrilleDepth;
        Slot surroundSlot = make.Surround switch
        {
            "chrome" => Slot.Chrome, "black" => Slot.Trim, _ => Slot.Panel,
        };
        Slot barSlot = surroundSlot;
        float sw = MathF.Min(0.014f, MathF.Min(0.18f * h, 0.12f * w));
        float proud = Math.Clamp(depth * 0.7f, 0.004f, 0.010f);
        float ix0 = x0 + sw, ix1 = x1 - sw, iy0 = y0 + sw, iy1 = y1 - sw;
        if (ix1 - ix0 <= 0.005f || iy1 - iy0 <= 0.005f) return;
        float z0 = zFace + 0.0005f;

        var surround = new MeshBuilder();
        AddAxisBox(surround, new Vector3(x0, y0, z0), new Vector3(x1, y0 + sw, z0 + proud));
        AddAxisBox(surround, new Vector3(x0, y1 - sw, z0), new Vector3(x1, y1, z0 + proud));
        AddAxisBox(surround, new Vector3(x0, iy0, z0), new Vector3(x0 + sw, iy1, z0 + proud));
        AddAxisBox(surround, new Vector3(x1 - sw, iy0, z0), new Vector3(x1, iy1, z0 + proud));
        surround.Into(pieces, Kind.GrilleSurround, surroundSlot, -1, 0);

        float innerW = ix1 - ix0, innerH = iy1 - iy0;
        int n = Math.Max(1, make.GrilleBars);
        void Bar(float bx0, float bx1, float by0, float by1, float zFront)
        {
            var b = new MeshBuilder();
            AddAxisBox(b, new Vector3(bx0, by0, z0), new Vector3(bx1, by1, zFront));
            b.Into(pieces, Kind.GrilleBar, barSlot, -1, 0);
        }
        void Horizontals(int count, float thicknessScale, float zFront)
        {
            float step = innerH / count, th = MathF.Min(step * thicknessScale, 0.012f);
            for (int i = 0; i < count; i++)
            {
                float cy = iy0 + step * (i + 0.5f);
                Bar(ix0, ix1, cy - th / 2f, cy + th / 2f, zFront);
            }
        }
        void Verticals(int count, float thicknessScale, float zFront)
        {
            float step = innerW / count, th = MathF.Min(step * thicknessScale, 0.012f);
            for (int i = 0; i < count; i++)
            {
                float cx = ix0 + step * (i + 0.5f);
                Bar(cx - th / 2f, cx + th / 2f, iy0, iy1, zFront);
            }
        }
        switch (make.Grille)
        {
            case GrillePattern.Horizontal:
                Horizontals(n, 0.38f, z0 + depth);
                break;
            case GrillePattern.Vertical:
                Verticals(n, 0.38f, z0 + depth);
                break;
            case GrillePattern.EggCrate:
                Horizontals(n, 0.34f, z0 + depth);
                Verticals(n, 0.34f, z0 + depth * 0.8f);
                break;
            case GrillePattern.FineMesh:
                Horizontals(n, 0.24f, z0 + depth);
                Verticals(n, 0.24f, z0 + depth * 0.85f);
                break;
            case GrillePattern.Split:
                Horizontals(n, 0.32f, z0 + depth * 0.75f);
                {
                    float centre = (x0 + x1) * 0.5f;
                    float cw = Math.Clamp(w * 0.05f, 0.016f, 0.032f);
                    Bar(centre - cw / 2f, centre + cw / 2f, iy0, iy1, z0 + depth + 0.002f);
                }
                break;
            case GrillePattern.Slot:
                {
                    var panel = new MeshBuilder();
                    float panelDepth = MathF.Min(depth * 0.5f, 0.003f);
                    AddAxisBox(panel, new Vector3(ix0, iy0, z0), new Vector3(ix1, iy1, z0 + panelDepth));
                    panel.Into(pieces, Kind.GrillePanel, Slot.Panel, -1, 0);
                    Horizontals(n, 0.30f, z0 + depth);
                }
                break;
        }
    }

    private const float BadgeHalfWidth = 0.042f, BadgeHalfHeight = 0.038f;
    private const float BadgeChromeBack = 0.0012f, BadgeChromeFront = 0.0045f, BadgeEnamelFront = 0.0058f;
    private const float WordmarkHeight = 0.032f, WordmarkProud = 0.0035f, WordmarkBaseProud = 0.0008f;
    // A stroke about a sixth of the letter's height, as the block capitals on period boot lids (ESTIMATE from photographs).
    private const float WordmarkStroke = 0.16f;
    // The smallest letters a period tail carried (ESTIMATE: 20 mm script and block names on 1960s tail panels), and
    // the paint left between a letter and a lamp's bezel.
    private const float WordmarkMinHeight = 0.02f, WordmarkLampClearance = 0.012f;

    private readonly record struct BadgeFrame(Vector3 Origin, Vector3 Right, Vector3 Up, Vector3 Normal)
    {
        public Vector3 At(float u, float v, float proud) => Origin + Right * u + Up * v + Normal * proud;
    }

    private static BadgeFrame MakeFrame(Vector3 origin, Vector3 normal)
    {
        normal = Vector3.Normalize(normal);
        var right = Vector3.Cross(normal, Vector3.UnitY);
        if (right.LengthSquared() < 1e-6f) right = Vector3.Cross(normal, Vector3.UnitX);
        right = Vector3.Normalize(right);
        var up = Vector3.Normalize(Vector3.Cross(right, normal));
        return new BadgeFrame(origin, right, up, normal);
    }

    // Emblems on the grille (when the opening is tall enough) or nose and on the boot lid or tailgate, the make's
    // wordmark below the rear emblem, and two small front-wing badges on cars sold before 1980. The chrome shape is
    // the Chrome slot, the enamel inlay the new Badge slot (the make's enamel, never a livery's), and wordmark
    // letters are the Chrome slot raised from a stroke font in code.
    private static void AddBadges(Outline o, Fit fit, Make make, List<Piece> pieces)
    {
        float across = fit.Width / o.Width, half = fit.Length * 0.5f;
        Fitting? grille = null;
        foreach (var f in o.Fittings)
            if (f.Slot == Slot.Grille && f.End == "front") { grille = f; break; }
        bool onGrille = false;
        if (grille is { } g)
        {
            float gw = (g.X.Y - g.X.X) * across, gh = g.Y.Y - g.Y.X;
            onGrille = gw >= 2f * BadgeHalfWidth + 0.03f && gh >= 2f * BadgeHalfHeight + 0.02f;
        }
        if (onGrille && grille is { } gr)
        {
            float gx = (gr.X.X + gr.X.Y) * 0.5f * across;
            float gy = (gr.Y.X + gr.Y.Y) * 0.5f;
            float z = half + gr.Proud + make.GrilleDepth + 0.0035f;
            AddEmblem(MakeFrame(new Vector3(gx, gy, z), Vector3.UnitZ), BadgeHalfWidth, BadgeHalfHeight, make, pieces, 0, false);
        }
        else
        {
            float top = At(o.Top, o.FrontTip), sill = At(o.Sill, o.FrontTip);
            float y;
            if (grille is { } gs)
            {
                float minY = gs.Y.Y + BadgeHalfHeight + 0.008f;
                float maxY = top - BadgeHalfHeight - 0.008f;
                y = maxY >= minY ? (minY + maxY) * 0.5f
                                 : MathF.Min(top - BadgeHalfHeight * 0.6f, MathF.Max(gs.Y.Y + BadgeHalfHeight * 0.4f, sill + 0.1f));
            }
            else
            {
                y = MathF.Max(sill + 0.2f, top - 0.14f);
                y = MathF.Min(y, top - BadgeHalfHeight - 0.008f);
            }
            AddEmblem(MakeFrame(new Vector3(0f, y, half), Vector3.UnitZ), BadgeHalfWidth, BadgeHalfHeight, make, pieces, 0, false);
        }

        float topR = At(o.Top, o.RearTip), beltR = At(o.Belt, o.RearTip), sillR = At(o.Sill, o.RearTip);
        float yRear = MathF.Min(topR - BadgeHalfHeight - 0.025f, beltR + 0.11f);
        yRear = MathF.Max(yRear, sillR + BadgeHalfHeight + 0.08f);
        AddEmblem(MakeFrame(new Vector3(0f, yRear, -half), -Vector3.UnitZ), BadgeHalfWidth, BadgeHalfHeight, make, pieces, 0, false);
        // The name fits between the tail lamps at its height: a tail panel lit across its width (the 1969 coupe) takes
        // smaller letters, and one too narrow even for those carries the emblem alone, as such tails did.
        float wordTop = yRear - BadgeHalfHeight - 0.012f, clear = float.MaxValue;
        foreach (var f in o.Fittings)
        {
            if (f.End != "rear" || f.Hidden || f.Slot is not (Slot.TailLamp or Slot.Indicator)) continue;
            if (f.Y.Y < wordTop - WordmarkHeight || f.Y.X > wordTop) continue;
            float inner = f.Pair ? f.X.X * across
                        : f.X.X < 0f && f.X.Y > 0f ? 0f : MathF.Min(MathF.Abs(f.X.X), MathF.Abs(f.X.Y)) * across;
            clear = MathF.Min(clear, inner - WordmarkLampClearance);
        }
        float h = MathF.Min(WordmarkHeight, WordmarkHeight * clear / (WordmarkWidth(make, WordmarkHeight) * 0.5f));
        if (h >= WordmarkMinHeight)
            AddWordmark(MakeFrame(new Vector3(0f, wordTop - h, -half), -Vector3.UnitZ), make, h, pieces);

        if (o.Year < 1980)
        {
            bool any = false;
            float frontDoor = 0f;
            foreach (var door in o.Doors)
                foreach (var p in door) { frontDoor = MathF.Max(frontDoor, p.X); any = true; }
            float sWing = any ? MathF.Min(frontDoor + 0.22f, o.Wheelbase - 0.5f) : o.FrontTip - 0.7f;
            sWing = MathF.Max(sWing, (o.RearTip + o.FrontTip) * 0.5f);
            float belt = At(o.Belt, sWing), sill = At(o.Sill, sWing);
            float yWing = Math.Clamp(belt - 0.13f, sill + 0.12f, belt - 0.05f);
            foreach (int side in new[] { -1, 1 })
            {
                var p = SidePoint(o, fit, across, side, sWing, yWing);
                var right = SideNormal(o, fit, across, 1, sWing, yWing);
                var n = new Vector3(side * right.X, right.Y, right.Z);
                AddEmblem(MakeFrame(p + n * 0.002f, n), 0.026f, 0.023f, make, pieces, side, true);
            }
        }
    }

    private static void AddEmblem(BadgeFrame f, float halfW, float halfH, Make make, List<Piece> pieces, int side, bool wing)
    {
        var (chrome, enamel) = EmblemShape(make.Emblem);
        var cb = new MeshBuilder();
        foreach (var poly in chrome) AddBadgePrism(cb, f, poly, halfW, halfH, BadgeChromeBack, BadgeChromeFront);
        cb.Into(pieces, wing ? Kind.WingBadgeBase : Kind.BadgeBase, Slot.Chrome, -1, side);
        var eb = new MeshBuilder();
        foreach (var poly in enamel) AddBadgePrism(eb, f, poly, halfW, halfH, BadgeChromeFront, BadgeEnamelFront);
        eb.Into(pieces, wing ? Kind.WingBadgeEnamel : Kind.BadgeEnamel, Slot.Badge, -1, side);
    }

    private static void AddBadgePrism(MeshBuilder b, BadgeFrame f, Vector2[] poly, float halfW, float halfH,
                                      float zBack, float zFront)
    {
        int n = poly.Length;
        if (n < 3) return;
        var pts = new Vector2[n];
        float area = 0f;
        for (int i = 0; i < n; i++)
        {
            pts[i] = new Vector2(poly[i].X * halfW, poly[i].Y * halfH);
            var c = poly[(i + 1) % n];
            area += poly[i].X * c.Y - c.X * poly[i].Y;
        }
        if (area < 0f) Array.Reverse(pts);
        var outline = pts.Select(p => new Point2(p.X, p.Y)).ToList();
        var tris = Polygons.Triangulate(outline);
        var front = new int[n];
        var back = new int[n];
        for (int i = 0; i < n; i++)
        {
            var p = f.Origin + f.Right * pts[i].X + f.Up * pts[i].Y;
            front[i] = b.Add(p + f.Normal * zFront);
            back[i] = b.Add(p + f.Normal * zBack);
        }
        for (int t = 0; t + 2 < tris.Count; t += 3)
            b.Tri(front[tris[t]], front[tris[t + 1]], front[tris[t + 2]], f.Normal);
        for (int i = 0; i < n; i++)
        {
            int j = (i + 1) % n;
            var e = pts[j] - pts[i];
            var hint = Vector3.Normalize(f.Right * e.Y - f.Up * e.X + f.Normal * 0.05f);
            b.Quad(back[i], back[j], front[j], front[i], hint);
        }
    }

    private static (Vector2[][] Chrome, Vector2[][] Enamel) EmblemShape(string name)
    {
        Vector2[][] chrome = name switch
        {
            "heart" => new[] { P(0, 0.55f, 0.32f, 0.9f, 0.72f, 0.95f, 0.96f, 0.62f, 0.95f, 0.16f, 0.55f, -0.35f, 0, -1f,
                                 -0.55f, -0.35f, -0.95f, 0.16f, -0.96f, 0.62f, -0.72f, 0.95f, -0.32f, 0.9f) },
            "lark-wing" => new[] { P(-1f, -0.55f, 0.2f, -0.7f, 1f, -0.32f, 0.45f, -0.12f, 0.95f, 0.12f, 0.25f, 0.16f,
                                     0.55f, 0.58f, -0.15f, 0.36f, -1f, 0.45f, -0.75f, -0.05f) },
            "rising-sun" => new[] { Arch(0f, -0.12f, 0.78f, 6), Rect(-0.95f, -0.62f, 0.95f, -0.38f) },
            "hawk-head" => new[] { P(-0.5f, -0.85f, -0.7f, 0.1f, -0.4f, 0.75f, 0.1f, 0.85f, 0.3f, 0.45f, 1f, 0.08f,
                                     0.25f, -0.12f, 0.35f, -0.85f) },
            "flame" => new[] { P(0, -1f, 0.45f, -0.5f, 0.6f, 0f, 0.4f, 0.45f, 0.25f, 0.9f, 0.05f, 0.5f, -0.05f, 0.15f,
                                 -0.35f, 0.55f, -0.55f, 0.1f, -0.5f, -0.45f) },
            "storm-bird" => new[] { P(0.45f, 1f, -0.55f, 0f, -0.05f, 0f, -0.45f, -1f, 0.55f, 0.1f, 0.05f, 0.1f) },
            "ash-leaf" => new[] { P(0, -1f, 0.35f, -0.55f, 0.5f, 0f, 0.35f, 0.55f, 0f, 1f, -0.35f, 0.55f, -0.5f, 0f,
                                     -0.35f, -0.55f), Rect(-0.055f, -1.1f, 0.055f, -0.85f) },
            "crown" => new[] { P(-1f, -0.85f, 1f, -0.85f, 1f, -0.55f, 0.9f, 0.15f, 0.5f, -0.1f, 0.3f, 0.8f, 0f, 0.15f,
                                  -0.3f, 0.8f, -0.5f, -0.1f, -0.9f, 0.15f, -1f, -0.55f) },
            "keyhole" => new[] { Circle(0f, 0.38f, 0.42f, 8), P(-0.22f, 0.25f, 0.22f, 0.25f, 0.36f, -0.9f, -0.36f, -0.9f) },
            "anvil" => new[] { P(-1f, 0.55f, 0.45f, 0.55f, 0.95f, 0.25f, 0.45f, 0.15f, 0.45f, -0.05f, 0.25f, -0.05f,
                                 0.45f, -0.65f, 0.7f, -0.95f, -0.7f, -0.95f, -0.45f, -0.65f, -0.25f, -0.05f, -0.45f, -0.05f,
                                 -0.45f, 0.15f, -1f, 0.15f) },
            "battlement" => new[] { P(-1f, -0.8f, 1f, -0.8f, 1f, 0.2f, 0.6f, 0.2f, 0.6f, 0.8f, 0.2f, 0.8f, 0.2f, 0.2f,
                                      -0.2f, 0.2f, -0.2f, 0.8f, -0.6f, 0.8f, -0.6f, 0.2f, -1f, 0.2f) },
            "ridge" => new[] { P(-1f, -0.6f, 1f, -0.6f, 1f, -0.1f, 0.6f, 0.7f, 0.25f, 0.1f, 0f, 0.95f, -0.25f, 0.1f,
                                 -0.6f, 0.7f, -1f, -0.1f) },
            "wind-lines" => new[] { Rect(-0.8f, 0.42f, 1f, 0.62f), Rect(-1f, 0.02f, 0.6f, 0.22f),
                                    Rect(-0.5f, -0.38f, 1f, -0.18f) },
            "four-point-star" => new[] { P(0f, 1f, 0.32f, 0.32f, 1f, 0f, 0.32f, -0.32f, 0f, -1f, -0.32f, -0.32f,
                                           -1f, 0f, -0.32f, 0.32f) },
            "cloud" => new[] { P(-1f, -0.5f, 1f, -0.5f, 1f, -0.05f, 0.75f, 0.25f, 0.4f, 0.3f, 0.2f, 0.75f, -0.1f, 0.8f,
                                 -0.35f, 0.4f, -0.7f, 0.35f, -0.95f, 0.05f) },
            "sprig" => new[] { Rect(-0.06f, -0.95f, 0.06f, 0.55f), Leaf(-0.32f, 0.3f, 0.45f, 0.2f, -28f),
                               Leaf(0.32f, 0.3f, 0.45f, 0.2f, 28f) },
            "valley" => new[] { P(-0.95f, 0.85f, -0.65f, 0.85f, 0f, -0.5f, -0.3f, -0.5f),
                                P(0.95f, 0.85f, 0.65f, 0.85f, 0f, -0.5f, 0.3f, -0.5f), Circle(0f, 0.55f, 0.28f, 8) },
            _ => throw new InvalidOperationException($"no emblem shape named {name}"),
        };
        var enamel = chrome.Select(p => ScaleAbout(p, 0.64f)).ToArray();
        return (chrome, enamel);
    }

    private static Vector2[] ScaleAbout(Vector2[] poly, float s)
    {
        float cx = 0f, cy = 0f;
        foreach (var p in poly) { cx += p.X; cy += p.Y; }
        cx /= poly.Length; cy /= poly.Length;
        return poly.Select(p => new Vector2(cx + (p.X - cx) * s, cy + (p.Y - cy) * s)).ToArray();
    }

    private static Vector2[] P(params float[] xy)
    {
        var p = new Vector2[xy.Length / 2];
        for (int i = 0; i < p.Length; i++) p[i] = new Vector2(xy[i * 2], xy[i * 2 + 1]);
        return p;
    }

    private static Vector2[] Rect(float x0, float y0, float x1, float y1)
        => new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) };

    private static Vector2[] Circle(float cx, float cy, float r, int n)
    {
        var p = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            float a = 2f * MathF.PI * i / n;
            p[i] = new Vector2(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r);
        }
        return p;
    }

    private static Vector2[] Arch(float cx, float cy, float r, int segments)
    {
        var p = new Vector2[segments + 1];
        for (int i = 0; i <= segments; i++)
        {
            float a = MathF.PI * i / segments;
            p[i] = new Vector2(cx + MathF.Cos(a) * r, cy + MathF.Sin(a) * r);
        }
        return p;
    }

    private static Vector2[] Leaf(float cx, float cy, float rx, float ry, float degrees)
    {
        float a = degrees * MathF.PI / 180f, ca = MathF.Cos(a), sa = MathF.Sin(a);
        float[] xs = { -1f, -0.35f, 0.35f, 1f, 0.35f, -0.35f };
        float[] ys = { 0f, -0.75f, -0.75f, 0f, 0.75f, 0.75f };
        var p = new Vector2[xs.Length];
        for (int i = 0; i < p.Length; i++)
        {
            float x = xs[i] * rx, y = ys[i] * ry;
            p[i] = new Vector2(cx + x * ca - y * sa, cy + x * sa + y * ca);
        }
        return p;
    }

    // A letter's width and the gap after it, by the make's style, for letters h high.
    private static (float Width, float Gap) LetterPitch(Make make, float h) => make.Wordmark switch
    {
        WordmarkStyle.Wide => (h * 0.66f, h * 0.42f), WordmarkStyle.Narrow => (h * 0.48f, h * 0.26f),
        WordmarkStyle.Spaced => (h * 0.56f, h * 0.78f), _ => (h * 0.58f, h * 0.36f),
    };

    private static float WordmarkWidth(Make make, float h)
    {
        var (w, gap) = LetterPitch(make, h);
        return make.Name.Length * w + (make.Name.Length - 1) * gap;
    }

    private static void AddWordmark(BadgeFrame frame, Make make, float h, List<Piece> pieces)
    {
        string text = make.Name.ToUpperInvariant();
        var (w, gap) = LetterPitch(make, h);
        float total = WordmarkWidth(make, h);
        float start = -total * 0.5f;
        var b = new MeshBuilder();
        for (int i = 0; i < text.Length; i++)
        {
            if (!LetterStrokes.TryGetValue(text[i], out var strokes)) continue;
            float ox = start + i * (w + gap);
            foreach (var (x0, y0, x1, y1) in strokes)
            {
                var p0 = frame.At(ox + x0 * w, y0 * h, 0f);
                var p1 = frame.At(ox + x1 * w, y1 * h, 0f);
                AddLetterStroke(b, frame.Normal, p0, p1, h * WordmarkStroke, WordmarkProud, WordmarkBaseProud);
            }
        }
        b.Into(pieces, Kind.Wordmark, Slot.Chrome, -1, 0);
    }

    // A letter's face is flat, as a stamped chrome letter's is: a peaked ridge tilts both faces to the street and
    // reads as the panel's own grey, where a flat face catches the sky the way the emblem's does.
    private static void AddLetterStroke(MeshBuilder b, Vector3 normal, Vector3 p0, Vector3 p1, float width, float proud,
                                        float baseProud)
    {
        var d = p1 - p0;
        if (d.LengthSquared() < 1e-10f) return;
        d = Vector3.Normalize(d);
        var side = Vector3.Cross(normal, d);
        if (side.LengthSquared() < 1e-8f) side = Vector3.Cross(Vector3.UnitX, d);
        if (side.LengthSquared() < 1e-8f) return;
        side = Vector3.Normalize(side);
        // The stroke runs half its width past each end, so strokes meeting at a corner close it.
        p0 -= d * (width * 0.5f);
        p1 += d * (width * 0.5f);
        float hw = width * 0.5f, tw = hw * 0.7f;
        var bn = normal * baseProud;
        var an = normal * (baseProud + proud);
        int a0 = b.Add(p0 + side * hw + bn), a1 = b.Add(p1 + side * hw + bn);
        int b0 = b.Add(p0 - side * hw + bn), b1 = b.Add(p1 - side * hw + bn);
        int c0 = b.Add(p0 + side * tw + an), c1 = b.Add(p1 + side * tw + an);
        int e0 = b.Add(p0 - side * tw + an), e1 = b.Add(p1 - side * tw + an);
        b.Quad(c0, c1, e1, e0, normal);
        b.Quad(a0, a1, c1, c0, normal + side);
        b.Quad(b0, b1, e1, e0, normal - side);
        b.Quad(a0, b0, e0, c0, normal - d);
        b.Quad(a1, b1, e1, c1, normal + d);
    }

    private static void AddBonnetOrnament(Outline o, Fit fit, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        float s = MathF.Max(o.Windscreen.Y + 0.25f, o.FrontTip - 0.35f);
        if (s > o.FrontTip - 0.12f) s = (o.Windscreen.Y + o.FrontTip) * 0.5f;
        if (s <= o.Windscreen.Y + 0.05f) return;
        var p = TopPoint(o, fit, across, s, 0f);
        var n = TopNormal(o, fit, across, s, 0f);
        var acrossAxis = Vector3.Normalize(Vector3.UnitX - n * n.X);
        var alongAxis = Vector3.Normalize(Vector3.Cross(acrossAxis, n));
        var b = new MeshBuilder();
        var baseCentre = p + n * 0.0015f;
        AddOvalDisc(b, baseCentre, n, acrossAxis, alongAxis, 0.030f, 0.022f, 0.007f, 8);
        var top = baseCentre + n * 0.007f;
        var tip = top + n * 0.040f - alongAxis * 0.006f;
        AddTube(b, top, tip, 0.007f, 0.0045f, 6);
        Vector2[] wing = P(-1f, 0.35f, -0.3f, -0.25f, 0.25f, -0.4f, 1f, 0.15f, 0.4f, 0.1f, 0.15f, 0.65f,
                           -0.15f, 0.25f, -0.55f, 0.5f);
        var origin = tip + n * 0.012f;
        AddBadgePrism(b, new BadgeFrame(origin, alongAxis, n, acrossAxis), wing, 0.055f, 0.026f, 0.001f, 0.0055f);
        AddBadgePrism(b, new BadgeFrame(origin, alongAxis, n, -acrossAxis), wing, 0.055f, 0.026f, 0.001f, 0.0055f);
        b.Into(pieces, Kind.BonnetOrnament, Slot.Chrome, -1, 0);
    }

    internal static IReadOnlyDictionary<char, (float X0, float Y0, float X1, float Y1)[]> Glyphs => LetterStrokes;

    private static readonly Dictionary<char, (float X0, float Y0, float X1, float Y1)[]> LetterStrokes = new()
    {
        ['A'] = new[] { (0f, 0f, 0.5f, 1f), (0.5f, 1f, 1f, 0f), (0.15f, 0.38f, 0.85f, 0.38f) },
        ['B'] = new[] { (0f, 0f, 0f, 1f), (0f, 1f, 0.8f, 1f), (0.8f, 1f, 0.8f, 0.55f), (0f, 0.55f, 0.8f, 0.55f),
                        (0.8f, 0.55f, 0.8f, 0f), (0f, 0f, 0.8f, 0f) },
        ['C'] = new[] { (0f, 1f, 1f, 1f), (0f, 1f, 0f, 0f), (0f, 0f, 1f, 0f) },
        ['D'] = new[] { (0f, 0f, 0f, 1f), (0f, 1f, 0.7f, 1f), (0.7f, 1f, 1f, 0.8f), (1f, 0.8f, 1f, 0.2f),
                        (1f, 0.2f, 0.7f, 0f), (0f, 0f, 0.7f, 0f) },
        ['E'] = new[] { (0f, 0f, 0f, 1f), (0f, 1f, 1f, 1f), (0f, 0.55f, 0.75f, 0.55f), (0f, 0f, 1f, 0f) },
        ['F'] = new[] { (0f, 0f, 0f, 1f), (0f, 1f, 1f, 1f), (0f, 0.55f, 0.75f, 0.55f) },
        ['G'] = new[] { (0f, 1f, 1f, 1f), (0f, 1f, 0f, 0f), (0f, 0f, 1f, 0f), (1f, 0f, 1f, 0.5f), (0.5f, 0.5f, 1f, 0.5f) },
        ['H'] = new[] { (0f, 0f, 0f, 1f), (1f, 0f, 1f, 1f), (0f, 0.55f, 1f, 0.55f) },
        ['I'] = new[] { (0.5f, 0f, 0.5f, 1f), (0.25f, 1f, 0.75f, 1f), (0.25f, 0f, 0.75f, 0f) },
        ['J'] = new[] { (0.8f, 1f, 0.8f, 0.2f), (0.8f, 0.2f, 0.6f, 0f), (0.6f, 0f, 0.2f, 0f), (0.2f, 0f, 0f, 0.2f) },
        ['K'] = new[] { (0f, 0f, 0f, 1f), (1f, 1f, 0.1f, 0.55f), (0.35f, 0.55f, 1f, 0f) },
        ['L'] = new[] { (0f, 0f, 0f, 1f), (0f, 0f, 1f, 0f) },
        ['M'] = new[] { (0f, 0f, 0f, 1f), (1f, 0f, 1f, 1f), (0f, 1f, 0.5f, 0.45f), (0.5f, 0.45f, 1f, 1f) },
        ['N'] = new[] { (0f, 0f, 0f, 1f), (1f, 0f, 1f, 1f), (0f, 1f, 1f, 0f) },
        ['O'] = new[] { (0f, 1f, 1f, 1f), (1f, 1f, 1f, 0f), (1f, 0f, 0f, 0f), (0f, 0f, 0f, 1f) },
        ['P'] = new[] { (0f, 0f, 0f, 1f), (0f, 1f, 0.8f, 1f), (0.8f, 1f, 0.8f, 0.5f), (0f, 0.5f, 0.8f, 0.5f) },
        ['Q'] = new[] { (0f, 1f, 1f, 1f), (1f, 1f, 1f, 0f), (1f, 0f, 0f, 0f), (0f, 0f, 0f, 1f), (0.6f, 0.25f, 1f, 0f) },
        ['R'] = new[] { (0f, 0f, 0f, 1f), (0f, 1f, 0.8f, 1f), (0.8f, 1f, 0.8f, 0.5f), (0f, 0.5f, 0.8f, 0.5f),
                        (0.45f, 0.5f, 1f, 0f) },
        ['S'] = new[] { (0f, 1f, 1f, 1f), (0f, 1f, 0f, 0.55f), (0f, 0.55f, 1f, 0.55f), (1f, 0.55f, 1f, 0f),
                        (0f, 0f, 1f, 0f) },
        ['T'] = new[] { (0f, 1f, 1f, 1f), (0.5f, 1f, 0.5f, 0f) },
        ['U'] = new[] { (0f, 1f, 0f, 0f), (0f, 0f, 1f, 0f), (1f, 0f, 1f, 1f) },
        ['V'] = new[] { (0f, 1f, 0.5f, 0f), (0.5f, 0f, 1f, 1f) },
        ['W'] = new[] { (0f, 1f, 0.25f, 0f), (0.25f, 0f, 0.5f, 0.65f), (0.5f, 0.65f, 0.75f, 0f), (0.75f, 0f, 1f, 1f) },
        ['X'] = new[] { (0f, 1f, 1f, 0f), (0f, 0f, 1f, 1f) },
        ['Y'] = new[] { (0f, 1f, 0.5f, 0.5f), (1f, 1f, 0.5f, 0.5f), (0.5f, 0.5f, 0.5f, 0f) },
        ['Z'] = new[] { (0f, 1f, 1f, 1f), (1f, 1f, 0f, 0f), (0f, 0f, 1f, 0f) },
    };

    // Black ceramic frit fired onto the 1990s flush glass in a band 40-60 mm wide round the windscreen and back
    // window, inside the rubber surround: a dark border that hides the glue line and reads at a distance.
    private const float FritProud = 0.001f;

    private static void AddFrits(Outline o, Fit fit, List<Piece> pieces)
    {
        if (o.Year < 1990) return;
        float across = fit.Width / o.Width;
        AddFrit(o, fit, across, o.Windscreen, pieces);
        if (o.BackWindow.Y - o.BackWindow.X > 0.02f)
            AddFrit(o, fit, across, o.BackWindow, pieces);
    }

    private static void AddFrit(Outline o, Fit fit, float across, Vector2 range, List<Piece> pieces)
    {
        float length = range.Y - range.X;
        float width = Math.Clamp(length * 0.25f, 0.040f, 0.060f);
        float edge = 0.010f + width * 0.5f;
        float s0 = range.X + edge, s1 = range.Y - edge;
        if (s1 - s0 < 0.01f)
        {
            edge = length * 0.25f;
            s0 = range.X + edge;
            s1 = range.Y - edge;
        }
        float Half(float s) => MathF.Max(TopHalf(o, s, across) - edge, 0.03f);
        var loop = new List<(Vector3 P, Vector3 N)>();
        void Across(float s, bool fromLeft)
        {
            float half = Half(s);
            int steps = Math.Max(2, (int)MathF.Ceiling(2f * half / 0.22f));
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)steps;
                float x = fromLeft ? -half + 2f * half * t : half - 2f * half * t;
                loop.Add((TopPoint(o, fit, across, s, x), TopNormal(o, fit, across, s, x)));
            }
        }
        void Along(float sFrom, float sTo, float sideX)
        {
            int steps = Math.Max(2, (int)MathF.Ceiling((sTo - sFrom) / 0.22f));
            for (int i = 0; i < steps; i++)
            {
                float s = sFrom + (sTo - sFrom) * i / steps;
                float x = Half(s) * sideX;
                loop.Add((TopPoint(o, fit, across, s, x), TopNormal(o, fit, across, s, x)));
            }
        }
        Across(s0, fromLeft: true);
        Along(s0, s1, 1f);
        Across(s1, fromLeft: false);
        Along(s1, s0, -1f);
        var b = new MeshBuilder();
        AddStrip(b, loop, closed: true, width, FritProud);
        b.Into(pieces, Kind.FritBand, Slot.Trim, -1, 0, width);
    }

    // Shut lines are dark strips lying on the skin along each panel's edge: 4 mm wide, a few millimetres of shadow
    // in the dark trim paint. The loft is not cut for them because the outlines' door and lid polygons cross many
    // rings and the strip follows any panel edge, as the handle dishes do.
    private const float GapWidth = 0.004f, GapProud = 0.0015f;
    private const float GapStep = 0.11f, GapArchStep = 0.03f;

    private static void AddGaps(Outline o, Fit fit, IReadOnlyList<CarFittings.DoorPanel> doors, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        int nDoors = o.Doors.Length;
        for (int sideIndex = 0; sideIndex < 2; sideIndex++)
        {
            int side = sideIndex == 0 ? -1 : 1;
            for (int d = 0; d < nDoors; d++)
            {
                int doorIndex = (side < 0 ? 0 : nDoors) + d;
                var b = new MeshBuilder();
                AddSideGap(b, o, fit, across, side, o.Doors[d], GapStep);
                b.Into(pieces, Kind.DoorGap, Slot.Trim, doorIndex, side, GapWidth);
            }
        }
        AddBonnetGap(o, fit, across, pieces);
        AddBootGap(o, fit, across, pieces);
        AddFuelFlapGap(o, fit, across, pieces);
    }

    private static void AddBonnetGap(Outline o, Fit fit, float across, List<Piece> pieces)
    {
        float s0 = o.Windscreen.Y + 0.015f, s1 = o.FrontTip - 0.025f;
        if (s1 - s0 < 0.10f) return;
        var b = new MeshBuilder();
        var loop = new List<Vector3>();
        var normals = new List<Vector3>();
        void Point(float s, float x)
        {
            loop.Add(TopPoint(o, fit, across, s, x));
            normals.Add(TopNormal(o, fit, across, s, x));
        }
        void Across(float s, bool leftToRight)
        {
            float half = MathF.Max(TopHalf(o, s, across) - 0.018f, 0.04f);
            int steps = Math.Max(2, (int)MathF.Ceiling(2f * half / GapStep));
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)steps;
                float x = leftToRight ? -half + 2f * half * t : half - 2f * half * t;
                Point(s, x);
            }
        }
        void Side(float sA, float sB, float sideX)
        {
            int steps = Math.Max(2, (int)MathF.Ceiling(MathF.Abs(sB - sA) / GapStep));
            for (int i = 0; i < steps; i++)
            {
                float s = sA + (sB - sA) * i / steps;
                float half = MathF.Max(TopHalf(o, s, across) - 0.018f, 0.04f);
                Point(s, sideX * half);
            }
        }
        // Rear edge across the cowl, right side forward, front edge back, left side rearward.
        Across(s0, leftToRight: true);
        Side(s0, s1, 1f);
        Across(s1, leftToRight: false);
        Side(s1, s0, -1f);
        AddStrip(b, Zip(loop, normals), closed: true, GapWidth, GapProud);
        b.Into(pieces, Kind.BonnetGap, Slot.Trim, -1, 0, GapWidth);
    }

    private static void AddBootGap(Outline o, Fit fit, float across, List<Piece> pieces)
    {
        float deck = o.BackWindow.X - o.RearTip;
        if (o.Bed == null && deck >= 0.22f)
        {
            float s0 = o.RearTip + 0.025f, s1 = o.BackWindow.X - 0.015f;
            if (s1 - s0 < 0.08f) return;
            var bootBuilder = new MeshBuilder();
            var loop = new List<Vector3>();
            var normals = new List<Vector3>();
            void Point(float s, float x)
            {
                loop.Add(TopPoint(o, fit, across, s, x));
                normals.Add(TopNormal(o, fit, across, s, x));
            }
            void Across(float s, bool leftToRight)
            {
                float half = MathF.Max(TopHalf(o, s, across) - 0.018f, 0.04f);
                int steps = Math.Max(2, (int)MathF.Ceiling(2f * half / GapStep));
                for (int i = 0; i < steps; i++)
                {
                    float t = i / (float)steps;
                    Point(s, leftToRight ? -half + 2f * half * t : half - 2f * half * t);
                }
            }
            void Side(float sA, float sB, float sideX)
            {
                int steps = Math.Max(2, (int)MathF.Ceiling(MathF.Abs(sB - sA) / GapStep));
                for (int i = 0; i < steps; i++)
                {
                    float s = sA + (sB - sA) * i / steps;
                    float half = MathF.Max(TopHalf(o, s, across) - 0.018f, 0.04f);
                    Point(s, sideX * half);
                }
            }
            Across(s0, leftToRight: true);
            Side(s0, s1, 1f);
            Across(s1, leftToRight: false);
            Side(s1, s0, -1f);
            AddStrip(bootBuilder, Zip(loop, normals), closed: true, GapWidth, GapProud);
            bootBuilder.Into(pieces, Kind.BootGap, Slot.Trim, -1, 0, GapWidth);
            return;
        }
        // A hatch, tailgate, van's rear doors or a pickup's tailgate: the loop is on the rear end face.
        float z = ZOf(o, fit, o.RearTip);
        var right = RightHalf(o, o.RearTip, z, fit, across);
        float low = At(o.Sill, o.RearTip) + 0.06f, high = MathF.Max(At(o.Top, o.RearTip) - 0.035f, low + 0.12f);
        if (high - low < 0.20f) return;
        float mid = (low + high) * 0.5f;
        float wLow = EndHalfWidth(right, low) - 0.04f, wHigh = EndHalfWidth(right, high) - 0.04f;
        float w = MathF.Max(MathF.Min(wLow, wHigh), 0.10f);
        var pts = new List<Vector3>();
        var ns = new List<Vector3>();
        void EndPoint(float x, float y)
        {
            pts.Add(new Vector3(x, y, z));
            ns.Add(new Vector3(0f, 0f, -1f));
        }
        int nx = Math.Max(2, (int)MathF.Ceiling(2f * w / GapStep));
        int ny = Math.Max(2, (int)MathF.Ceiling((high - low) / GapStep));
        for (int i = 0; i < nx; i++) EndPoint(-w + 2f * w * i / nx, low);
        for (int i = 0; i < ny; i++) EndPoint(w, low + (high - low) * i / ny);
        for (int i = 0; i < nx; i++) EndPoint(w - 2f * w * i / nx, high);
        for (int i = 0; i < ny; i++) EndPoint(-w, high - (high - low) * i / ny);
        var b = new MeshBuilder();
        AddStrip(b, Zip(pts, ns), closed: true, GapWidth, GapProud);
        b.Into(pieces, Kind.BootGap, Slot.Trim, -1, 0, GapWidth);
    }

    private static void AddFuelFlapGap(Outline o, Fit fit, float across, List<Piece> pieces)
    {
        float sC = o.RearTip * 0.45f;
        float belt = At(o.Belt, sC);
        float z = ZOf(o, fit, sC);
        var right = RightHalf(o, sC, z, fit, across);
        float low = right[7].Y;
        float yC = Math.Clamp(belt - 0.16f, low + 0.11f, MathF.Max(low + 0.11f, belt - 0.08f));
        const float halfS = 0.08f, halfY = 0.06f;
        var corners = new[]
        {
            new Vector2(sC - halfS, yC - halfY), new Vector2(sC + halfS, yC - halfY),
            new Vector2(sC + halfS, yC + halfY), new Vector2(sC - halfS, yC + halfY),
        };
        var b = new MeshBuilder();
        AddSideGap(b, o, fit, across, 1, corners, 0.055f);
        b.Into(pieces, Kind.FuelFlapGap, Slot.Trim, -1, 1, GapWidth);
    }

    // A shut-line loop on the side. Where a door's foot crosses a wheel arch's cut its edge stops at the arch and
    // starts again past it, so the strip is cut into runs that lie on the skin.
    private static void AddSideGap(MeshBuilder b, Outline o, Fit fit, float across, int side, Vector2[] polygon, float step)
    {
        var all = new List<(Vector2 At, bool Valid)>();
        bool Clamped(Vector2 p)
        {
            var r = RightHalf(o, p.X, ZOf(o, fit, p.X), fit, across);
            return p.Y < r[7].Y;
        }
        for (int e = 0; e < polygon.Length; e++)
        {
            var a = polygon[e]; var c = polygon[(e + 1) % polygon.Length];
            float len = Vector2.Distance(a, c);
            int steps = Math.Max(1, (int)MathF.Ceiling(len / step));
            for (int i = 0; i < steps; i++)
            {
                Vector2 p = Vector2.Lerp(a, c, i / (float)steps), q = Vector2.Lerp(a, c, (i + 1) / (float)steps);
                // A stretch lifted onto the arch's curve takes short chords, or they cut across the curve into the body.
                int fine = Clamped(p) || Clamped(q) ? Math.Max(1, (int)MathF.Ceiling(len / steps / GapArchStep)) : 1;
                for (int f = 0; f < fine; f++) all.Add((Vector2.Lerp(p, q, f / (float)fine), true));
            }
        }
        var runs = new List<List<(Vector3 P, Vector3 N)>>();
        var current = new List<(Vector3 P, Vector3 N)>();
        void Flush()
        {
            if (current.Count >= 2) runs.Add(current);
            current = new List<(Vector3 P, Vector3 N)>();
        }
        bool anyInvalid = false;
        foreach (var (p, _) in all)
        {
            float z = ZOf(o, fit, p.X);
            var r = RightHalf(o, p.X, z, fit, across);
            bool inBed = o.Bed is { } bed && p.X > bed.From && p.X < bed.To;
            float low = r[7].Y, rail = inBed ? r[5].Y : r[3].Y;
            if (p.Y < low - 0.02f || p.Y > rail + 0.05f) { anyInvalid = true; Flush(); continue; }
            float y = Math.Clamp(p.Y, low, rail);
            current.Add((SidePoint(o, fit, across, side, p.X, y),
                         SideNormal(o, fit, across, side, p.X, y)));
        }
        if (anyInvalid)
        {
            Flush();
            if (runs.Count > 1 && current.Count >= 2)
            {
                // The run crossing the polygon's start joins the last run through the loop's seam.
                runs[0].InsertRange(0, current);
                current = new List<(Vector3 P, Vector3 N)>();
            }
        }
        if (runs.Count == 0)
        {
            if (current.Count >= 2) AddStrip(b, current, closed: true, GapWidth, GapProud);
            return;
        }
        if (current.Count >= 2) runs.Add(current);
        foreach (var run in runs) AddStrip(b, run, closed: false, GapWidth, GapProud);
    }

    private static List<(Vector3 P, Vector3 N)> Zip(List<Vector3> points, List<Vector3> normals)
    {
        var path = new List<(Vector3 P, Vector3 N)>(points.Count);
        for (int i = 0; i < points.Count; i++) path.Add((points[i], normals[i]));
        return path;
    }

    private static float EndHalfWidth(Vector2[] right, float y)
    {
        float best = 0f;
        for (int i = 0; i + 1 < right.Length; i++)
        {
            var a = right[i]; var c = right[i + 1];
            if ((a.Y > y) == (c.Y > y)) continue;
            float x = a.X + (c.X - a.X) * (y - a.Y) / (c.Y - a.Y);
            best = MathF.Max(best, x);
        }
        return best > 0f ? best : right[0].X;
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
