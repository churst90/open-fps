using System.Numerics;
using OpenFPS.Geometry;
using static OpenFPS.Graphics.MeasuredBody;

namespace OpenFPS.Graphics;

// The cabins of the built bodies (docs/VEHICLE_FLEET.md step 6): seats, dashboard, wheel, mirror, carpet and trim.
// Figures come from the "cabins" table; the geometry is placed inside the lofted shell using its own outline curves.
internal static partial class BodyParts
{
    private const float CushionBack = 0.13f;
    private const float SeatLean = 10f * MathF.PI / 180f;
    private const float RoofThickness = 0.04f;
    private const float InteriorInset = 0.055f;

    /// <summary>The outline a built body gains from the cabins table, and the curves that bound its cabin.</summary>
    internal sealed class CabinSpace
    {
        public Outline O { get; }
        public Fit Fit { get; }
        public CabinFigure Spec { get; }
        public int Year { get; }
        public float Across { get; }
        public bool Rhd { get; }

        public CabinSpace(Outline o, Fit fit, CabinFigure spec, int year, bool rhd = false)
        {
            O = o;
            Fit = fit;
            Spec = spec;
            Year = year;
            Across = fit.Width / o.Width;
            Rhd = rhd;
        }

        public float WindscreenFootZ => ZOf(O, Fit, O.Windscreen.Y);
        public float WindscreenTopZ => ZOf(O, Fit, O.Windscreen.X);
        public float CabinRearZ => ZOf(O, Fit, O.BackWindow.X);
        public float RoofRearZ => ZOf(O, Fit, O.BackWindow.Y);

        public float FloorAt(float z) => At(O.Sill, SOfZ(O, Fit, z));

        public float RoofAt(float x, float z)
        {
            float s = SOfZ(O, Fit, z);
            float top = At(O.Top, s);
            float rail = MathF.Max(top - O.Camber, At(O.Belt, s));
            top = MathF.Max(top, rail);
            float half = MathF.Max(At(O.TopHalf, s) * Across, 0.05f);
            float ax = MathF.Abs(x);
            return ax <= half ? top - (top - rail) * (ax / half) * (ax / half) : rail;
        }

        public float CeilingAt(float x, float z) => RoofAt(x, z) - RoofThickness;

        public float SideAt(float z, float y)
        {
            var r = RightHalf(O, SOfZ(O, Fit, z), z, Fit, Across);
            float best = 0f;
            for (int i = 0; i + 1 < r.Length; i++)
            {
                var a = r[i];
                var c = r[i + 1];
                if ((a.Y > y) == (c.Y > y) || MathF.Abs(c.Y - a.Y) < 1e-6f) continue;
                float x = a.X + (c.X - a.X) * (y - a.Y) / (c.Y - a.Y);
                best = MathF.Max(best, x);
            }
            return best;
        }

        public float InnerHalfAt(float z, float y) => MathF.Max(0.06f, SideAt(z, y) - InteriorInset);
    }

    internal sealed record RowLayout(bool Front, CabinRow Row, float Z, float Floor, float Width, float Offset,
                                     string Kind, bool HeadRestraints, bool SplitBack, float CushionTop,
                                     float BackHeight, float HeadHeight, float HeadGap, float Headroom,
                                     bool Bolsters, bool Pleats, float CeilingX);

    internal static CabinSpace? SpaceOf(Outline o, Fit fit)
        => o.Cabin != "" && Cabins.TryGetValue(o.Cabin, out var spec) ? new CabinSpace(o, fit, spec, o.Year, o.Rhd) : null;

    private static void AddCabin(Outline o, Fit fit, List<Piece> pieces)
    {
        if (SpaceOf(o, fit) is not { } space) return;
        var rows = RowLayouts(space);
        AddSeats(space, pieces);
        AddDashboardAndConsole(space, rows, pieces);
        AddDoorCards(space, rows, pieces);
        AddSteeringWheel(space, rows, pieces);
        AddRearViewMirror(space, pieces);
        AddCarpetHeadlinerAndShelf(space, rows, pieces);
    }

    private static void AddCarpetHeadlinerAndShelf(CabinSpace space, IReadOnlyList<RowLayout> rows, List<Piece> pieces)
    {
        var o = space.O;
        var fit = space.Fit;
        float foot = space.WindscreenFootZ;
        float zFront = foot - 0.03f;
        float zRear = MathF.Min(space.CabinRearZ + 0.04f, zFront - 0.45f);
        const int nx = 4, nz = 6;
        var carpet = new MeshBuilder();
        var ci = new int[(nz + 1) * (nx + 1)];
        for (int iz = 0; iz <= nz; iz++)
        {
            float z = zRear + (zFront - zRear) * iz / nz;
            float floor = space.FloorAt(z);
            float lowSide = MathF.Min(space.SideAt(z, floor + 0.004f), space.SideAt(z, floor + 0.013f)) - 0.07f;
            float half = MathF.Max(0.06f, lowSide);
            for (int ix = 0; ix <= nx; ix++)
            {
                float ux = -1f + 2f * ix / nx;
                float x = ux * half;
                float hump = 0.018f * (1f - ux * ux);
                ci[iz * (nx + 1) + ix] = carpet.Add(new Vector3(x, floor + 0.012f + hump, z));
            }
        }
        for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                int a = ci[iz * (nx + 1) + ix], b = ci[iz * (nx + 1) + ix + 1];
                int c = ci[(iz + 1) * (nx + 1) + ix + 1], d = ci[(iz + 1) * (nx + 1) + ix];
                carpet.Quad(a, b, c, d, Vector3.UnitY);
            }
        carpet.Into(pieces, Kind.Carpet, Slot.Carpet, -1, 0);

        float hFront = space.WindscreenTopZ - 0.01f;
        float hRear = ZOf(o, fit, o.BackWindow.Y) + 0.025f;
        if (hFront - hRear < 0.25f) hRear = MathF.Max(hFront - 0.25f, ZOf(o, fit, o.BackWindow.X));
        var headliner = new MeshBuilder();
        var hi = new int[(nz + 1) * (nx + 1)];
        for (int iz = 0; iz <= nz; iz++)
        {
            float z = hRear + (hFront - hRear) * iz / nz;
            float s = SOfZ(o, fit, z);
            float half = MathF.Max(0.08f, At(o.TopHalf, s) * space.Across - 0.03f);
            for (int ix = 0; ix <= nx; ix++)
            {
                float ux = -1f + 2f * ix / nx;
                float x = ux * half;
                hi[iz * (nx + 1) + ix] = headliner.Add(new Vector3(x, space.CeilingAt(x, z) - 0.004f, z));
            }
        }
        for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                int a = hi[iz * (nx + 1) + ix], b = hi[iz * (nx + 1) + ix + 1];
                int c = hi[(iz + 1) * (nx + 1) + ix + 1], d = hi[(iz + 1) * (nx + 1) + ix];
                headliner.Quad(a, b, c, d, -Vector3.UnitY);
            }
        headliner.Into(pieces, Kind.Headliner, Slot.Headliner, -1, 0);

        if (!space.Spec.ParcelShelf) return;
        var rear = rows.FirstOrDefault(r => !r.Front);
        if (rear == null) return;
        float sFront = rear.Z - CushionBack - MathF.Sin(SeatLean) * rear.BackHeight
                       - MathF.Cos(SeatLean) * rear.Row.BackThickness - 0.012f;
        float sRear = space.CabinRearZ + 0.025f;
        if (sFront < sRear + 0.08f) sFront = sRear + 0.08f;
        float y = At(o.Top, o.BackWindow.X) - 0.025f;
        y = MathF.Min(y, space.CeilingAt(0f, sRear) - 0.02f);
        y = MathF.Max(y, rear.CushionTop + 0.10f);
        float minSide = float.MaxValue;
        for (int i = 0; i <= 4; i++)
        {
            float z = sRear + (sFront - sRear) * i / 4f;
            minSide = MathF.Min(minSide, space.SideAt(z, y) - 0.02f);
        }
        float halfW = MathF.Max(0.16f, minSide);
        float zc = (sFront + sRear) / 2f;
        AddPad(pieces, Kind.ParcelShelf, Slot.Carpet, new Vector3(0f, y, zc),
               Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, halfW, (sFront - sRear) / 2f, 0.018f,
               4, 2, false, false, 0.010f);
    }

    internal sealed record WheelSetup(Vector3 Hub, float Diameter, float Rake, int Spokes, bool AirbagPad, float DriverX,
                                      float Floor);

    internal static WheelSetup DriverWheel(CabinSpace space, RowLayout? front = null)
    {
        front ??= RowLayouts(space).First(r => r.Front);
        var w = space.Spec.Wheel;
        float side = space.Rhd ? 1f : -1f;
        float x = side * MathF.Abs(w.Centre.X);
        if (front.Kind == "bucket") x = side * front.Offset;
        else
        {
            float hi = MathF.Max(0.05f, front.Width / 2f - 0.15f);
            x = Math.Clamp(x, -hi, hi);
        }
        float zW = space.WindscreenFootZ - w.Centre.Z;
        float floor = space.FloorAt(zW);
        float y = floor + w.Centre.Y;
        float ceil = space.CeilingAt(x, zW);
        y = MathF.Min(y, ceil - 0.10f - w.Diameter / 2f);
        if (space.O.Baked)
        {
            float rake = w.Rake * MathF.PI / 180f;
            float minor = space.Year < 1990 ? 0.015f : 0.018f;
            float vertical = MathF.Max(0.05f, w.Diameter / 2f - minor) * MathF.Cos(rake) + minor;
            float lowLimit = floor + vertical + 0.005f;
            if (y < lowLimit)
            {
                float topLimit = ceil - 0.015f - vertical;
                y = topLimit >= lowLimit ? Math.Clamp(y, lowLimit, topLimit) : (topLimit + lowLimit) / 2f;
            }
        }
        return new WheelSetup(new Vector3(x, y, zW), w.Diameter, w.Rake, w.SpokesFor(space.Year),
                              space.Year >= 1990 && w.AirbagPad, x, floor);
    }

    private static void AddSteeringWheel(CabinSpace space, IReadOnlyList<RowLayout> rows, List<Piece> pieces)
    {
        var wheel = DriverWheel(space, rows.First(r => r.Front));
        float rake = wheel.Rake * MathF.PI / 180f;
        var right = Vector3.UnitX;
        var up = new Vector3(0f, MathF.Cos(rake), MathF.Sin(rake));
        var normal = new Vector3(0f, MathF.Sin(rake), -MathF.Cos(rake));
        float minor = space.Year < 1990 ? 0.015f : 0.018f;
        float major = MathF.Max(0.05f, wheel.Diameter / 2f - minor);
        var rim = new MeshBuilder();
        AddTorus(rim, wheel.Hub, right, up, normal, major, minor, 14, 6);
        rim.Into(pieces, Kind.SteeringWheel, Slot.Wheel, -1, 0);

        var spokes = new MeshBuilder();
        int count = wheel.Spokes;
        float[] angles = count switch
        {
            2 => new[] { 0f, MathF.PI },
            4 => new[] { 0f, MathF.PI / 2f, MathF.PI, -MathF.PI / 2f },
            _ => new[] { 0f, MathF.PI, -MathF.PI / 2f },
        };
        float startR = wheel.AirbagPad ? 0.045f : 0.038f;
        float endR = major - minor * 0.55f;
        foreach (float a in angles)
        {
            var radial = right * MathF.Cos(a) + up * MathF.Sin(a);
            AddTube(spokes, wheel.Hub + radial * startR, wheel.Hub + radial * endR, 0.011f, 0.009f, 6);
        }
        spokes.Into(pieces, Kind.SteeringSpoke, Slot.Dash, -1, 0);

        if (wheel.AirbagPad)
            AddPad(pieces, Kind.SteeringHub, Slot.Dash, wheel.Hub + normal * 0.045f, right, up, normal,
                   0.075f, 0.062f, 0.055f, 2, 2, false, false, 0.018f);
        else
        {
            var hub = new MeshBuilder();
            AddOvalDisc(hub, wheel.Hub, normal, right, up, 0.055f, 0.055f, 0.040f, 8);
            hub.Into(pieces, Kind.SteeringHub, Slot.Dash, -1, 0);
        }

        var column = new MeshBuilder();
        AddTube(column, wheel.Hub - normal * 0.035f, wheel.Hub - normal * 0.24f, 0.024f, 0.030f, 6);
        column.Into(pieces, Kind.SteeringColumn, Slot.Dash, -1, 0);
    }

    private static void AddTorus(MeshBuilder b, Vector3 centre, Vector3 right, Vector3 up, Vector3 normal,
                                 float major, float minor, int segments, int sides)
    {
        var grid = new int[segments, sides];
        for (int i = 0; i < segments; i++)
        {
            float theta = 2f * MathF.PI * i / segments;
            var radial = right * MathF.Cos(theta) + up * MathF.Sin(theta);
            var ring = centre + radial * major;
            for (int k = 0; k < sides; k++)
            {
                float phi = 2f * MathF.PI * k / sides;
                var outward = radial * MathF.Cos(phi) + normal * MathF.Sin(phi);
                grid[i, k] = b.Add(ring + outward * minor);
            }
        }
        for (int i = 0; i < segments; i++)
            for (int k = 0; k < sides; k++)
            {
                float theta = 2f * MathF.PI * (i + 0.5f) / segments;
                float phi = 2f * MathF.PI * (k + 0.5f) / sides;
                var radial = right * MathF.Cos(theta) + up * MathF.Sin(theta);
                var hint = radial * MathF.Cos(phi) + normal * MathF.Sin(phi);
                int i1 = (i + 1) % segments, k1 = (k + 1) % sides;
                b.Quad(grid[i, k], grid[i1, k], grid[i1, k1], grid[i, k1], hint);
            }
    }

    private static void AddRearViewMirror(CabinSpace space, List<Piece> pieces)
    {
        var spec = space.Spec.Mirror;
        int year = space.Year;
        float width = spec.WidthFor(year), height = spec.HeightFor(year);
        float wsTop = space.WindscreenTopZ;
        float zMirror = wsTop - 0.035f;
        float ceiling = space.CeilingAt(0f, zMirror);
        float y = ceiling - spec.Drop;
        float inner = space.InnerHalfAt(zMirror, y);
        width = MathF.Min(width, MathF.Max(0.14f, 2f * inner - 0.05f));
        height = MathF.Min(height, 0.085f);
        AddPad(pieces, Kind.RearViewMirror, Slot.Trim, new Vector3(0f, y, zMirror),
               Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ, width / 2f, height / 2f, 0.030f, 2, 2, false, false, 0.010f);
        AddPad(pieces, Kind.RearViewGlass, Slot.MirrorGlass, new Vector3(0f, y, zMirror - 0.004f),
               Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ,
               MathF.Max(0.03f, width / 2f - 0.009f), MathF.Max(0.015f, height / 2f - 0.007f),
               0.006f, 2, 2, false, false, 0.002f);
        float zMount = wsTop - 0.008f;
        float yMount = MathF.Min(y + height / 2f + 0.085f, space.CeilingAt(0f, zMount) - 0.006f);
        var stem = new MeshBuilder();
        AddTube(stem, new Vector3(0f, yMount, zMount), new Vector3(0f, y + height / 2f - 0.004f, zMirror + 0.012f),
                0.009f, 0.011f, 6);
        stem.Into(pieces, Kind.RearViewStem, Slot.Trim, -1, 0);
    }

    private static void AddDashboardAndConsole(CabinSpace space, IReadOnlyList<RowLayout> rows, List<Piece> pieces)
    {
        var spec = space.Spec;
        var front = rows.First(r => r.Front);
        float footZ = space.WindscreenFootZ;
        float floor = space.FloorAt(footZ - MathF.Min(spec.DashDepth * 0.5f, 0.20f));
        float zFront = footZ - 0.01f;
        float zRear = zFront - spec.DashDepth;
        float dashTop = floor + spec.DashTop;
        float cowl = space.RoofAt(0f, footZ) - 0.035f;
        dashTop = MathF.Min(dashTop, cowl);
        if (space.O.Baked)
        {
            if (dashTop < floor + 0.42f) dashTop = cowl;
        }
        else dashTop = MathF.Max(dashTop, floor + 0.42f);
        float dashBottom = MathF.Min(dashTop - 0.10f, front.CushionTop + 0.05f);
        dashBottom = MathF.Max(dashBottom, floor + 0.20f);
        if (space.O.Baked) dashBottom = MathF.Min(dashBottom, dashTop - 0.06f);
        float inner = float.MaxValue;
        for (int i = 0; i <= 4; i++)
        {
            float zz = zRear + (zFront - zRear) * i / 4f;
            for (int j = 0; j <= 3; j++)
            {
                float yy = dashBottom + (dashTop - dashBottom) * j / 3f;
                inner = MathF.Min(inner, space.InnerHalfAt(zz, yy));
            }
        }
        float dashHalf = MathF.Max(0.22f, inner - 0.015f);
        AddPad(pieces, Kind.Dashboard, Slot.Dash, new Vector3(0f, dashTop, (zFront + zRear) / 2f),
               Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, dashHalf, (zFront - zRear) / 2f,
               dashTop - dashBottom, 8, 2, false, false, 0.028f);

        var wheel = DriverWheel(space, front);
        float hoodZ = footZ - spec.DashDepth * 0.45f;
        float hoodX = Math.Clamp(wheel.Hub.X, -(dashHalf - 0.18f), dashHalf - 0.18f);
        if (dashHalf < 0.20f) hoodX = 0f;
        float hoodInner = space.InnerHalfAt(hoodZ, dashTop + 0.05f);
        float hoodHalfW = MathF.Min(0.17f, MathF.Max(0.08f, MathF.Min(hoodInner - 0.02f, dashHalf - MathF.Abs(hoodX) - 0.02f)));
        float hoodTop = MathF.Min(dashTop + 0.055f, space.CeilingAt(hoodX, hoodZ) - 0.03f);
        if (hoodTop > dashTop + 0.015f)
            AddPad(pieces, Kind.BinnacleHood, Slot.Dash, new Vector3(hoodX, hoodTop, hoodZ),
                   Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, hoodHalfW, MathF.Min(0.11f, spec.DashDepth * 0.32f),
                   hoodTop - (dashTop - 0.005f), 4, 2, false, false, 0.018f);

        float stackHalf = MathF.Min(0.13f, MathF.Max(0.08f, dashHalf * 0.22f));
        float stackTop = dashTop - 0.025f;
        float stackBottom = MathF.Max(floor + 0.22f, front.CushionTop - 0.08f);
        float stackZ = zRear - 0.004f;
        if (stackTop - stackBottom > 0.12f)
            AddPad(pieces, Kind.CentreStack, Slot.Dash, new Vector3(0f, (stackTop + stackBottom) / 2f, stackZ),
                   Vector3.UnitX, Vector3.UnitY, -Vector3.UnitZ, stackHalf, (stackTop - stackBottom) / 2f, 0.05f,
                   2, 4, false, false, 0.014f);

        // Console: between buckets, or the low tunnel ahead of a bench.
        float gapHalf = front.Kind == "bucket" ? front.Offset - front.Width / 2f - 0.012f : 0f;
        float cZ0, cZ1, cHalf, cTop;
        if (front.Kind == "bucket" && gapHalf >= 0.035f)
        {
            cHalf = MathF.Min(0.10f, gapHalf);
            cZ0 = front.Z - 0.06f;
            cZ1 = zRear + 0.01f;
            cTop = floor + 0.25f;
        }
        else
        {
            float benchFront = front.Z + front.Row.CushionLength - CushionBack;
            cHalf = 0.10f;
            cZ0 = benchFront + 0.03f;
            cZ1 = MathF.Max(cZ0 + 0.12f, zFront - 0.03f);
            cTop = MathF.Min(floor + 0.21f, dashBottom - 0.05f);
        }
        if (cZ1 > cZ0 + 0.08f)
        {
            AddPad(pieces, Kind.Console, Slot.Dash, new Vector3(0f, cTop, (cZ0 + cZ1) / 2f),
                   Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, cHalf, (cZ1 - cZ0) / 2f,
                   MathF.Max(0.05f, cTop - (floor + 0.03f)), 2, 3, false, false, 0.018f);
        }
        if (spec.ShifterFor(space.Year) == "floor" && cZ1 > cZ0 + 0.08f)
        {
            float shiftZ = cZ1 - MathF.Min(0.16f, (cZ1 - cZ0) * 0.35f);
            AddPad(pieces, Kind.Shifter, Slot.Dash, new Vector3(0f, cTop + 0.01f, shiftZ),
                   Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, 0.03f, 0.04f, 0.03f, 2, 2, false, false, 0.01f);
            var b = new MeshBuilder();
            AddTube(b, new Vector3(0f, cTop, shiftZ), new Vector3(0f, cTop + 0.16f, shiftZ - 0.04f), 0.012f, 0.012f, 6);
            AddTube(b, new Vector3(0f, cTop + 0.16f, shiftZ - 0.04f), new Vector3(0f, cTop + 0.20f, shiftZ - 0.05f),
                    0.020f, 0.020f, 6);
            b.Into(pieces, Kind.Shifter, Slot.Dash, -1, 0);
        }
        else
        {
            float towardCentre = space.Rhd ? -1f : 1f;
            Vector3 a = wheel.Hub + new Vector3(towardCentre * 0.04f, -0.06f, -0.015f);
            Vector3 c = a + new Vector3(towardCentre * 0.17f, -0.045f, -0.045f);
            var b = new MeshBuilder();
            AddTube(b, a, c, 0.010f, 0.010f, 6);
            AddTube(b, c, c + new Vector3(towardCentre * 0.025f, -0.006f, -0.006f), 0.019f, 0.019f, 6);
            b.Into(pieces, Kind.Shifter, Slot.Dash, -1, 0);
        }

        // Vents as recessed dark slots inside a raised frame, on the dash top and the centre stack.
        float ventX = MathF.Min(0.29f, dashHalf * 0.56f);
        float ventZ = zFront - MathF.Min(0.10f, spec.DashDepth * 0.28f);
        foreach (float x in new[] { -ventX, ventX })
            AddTopVent(pieces, x, dashTop, ventZ);
        foreach (float x in new[] { -stackHalf * 0.48f, stackHalf * 0.48f })
            AddRearVent(pieces, x, stackTop - 0.075f, stackZ);

        float passenger = space.Rhd ? -1f : 1f;
        float lineX0 = passenger * 0.14f, lineX1 = passenger * MathF.Max(0.20f, dashHalf - 0.07f);
        float lineY = MathF.Max(dashBottom + 0.04f, dashTop - 0.17f);
        if (MathF.Abs(lineX1 - lineX0) > 0.06f)
        {
            var b = new MeshBuilder();
            AddAxisBox(b, new Vector3(MathF.Min(lineX0, lineX1), lineY - 0.003f, zRear - 0.006f),
                       new Vector3(MathF.Max(lineX0, lineX1), lineY + 0.003f, zRear - 0.001f));
            b.Into(pieces, Kind.GloveLine, Slot.Trim, -1, 0);
        }
    }

    private static void AddTopVent(List<Piece> pieces, float x, float top, float z)
    {
        const float halfW = 0.075f, halfL = 0.032f, lip = 0.012f, rimH = 0.010f, slotH = 0.004f;
        var frame = new MeshBuilder();
        AddAxisBox(frame, new Vector3(x - halfW - lip, top - 0.002f, z - halfL - lip),
                   new Vector3(x + halfW + lip, top + rimH, z - halfL));
        AddAxisBox(frame, new Vector3(x - halfW - lip, top - 0.002f, z + halfL),
                   new Vector3(x + halfW + lip, top + rimH, z + halfL + lip));
        AddAxisBox(frame, new Vector3(x - halfW - lip, top - 0.002f, z - halfL),
                   new Vector3(x - halfW, top + rimH, z + halfL));
        AddAxisBox(frame, new Vector3(x + halfW, top - 0.002f, z - halfL),
                   new Vector3(x + halfW + lip, top + rimH, z + halfL));
        frame.Into(pieces, Kind.VentFrame, Slot.Dash, -1, 0);
        var slot = new MeshBuilder();
        int a = slot.Add(new Vector3(x - halfW, top + slotH, z - halfL));
        int b = slot.Add(new Vector3(x + halfW, top + slotH, z - halfL));
        int c = slot.Add(new Vector3(x + halfW, top + slotH, z + halfL));
        int d = slot.Add(new Vector3(x - halfW, top + slotH, z + halfL));
        slot.Quad(a, b, c, d, Vector3.UnitY);
        slot.Into(pieces, Kind.Vent, Slot.Trim, -1, 0);
    }

    private static void AddRearVent(List<Piece> pieces, float x, float y, float z)
    {
        const float halfW = 0.048f, halfH = 0.022f, lip = 0.009f, rim = 0.010f, slotRecess = 0.002f;
        var frame = new MeshBuilder();
        AddAxisBox(frame, new Vector3(x - halfW - lip, y - halfH - lip, z - rim),
                   new Vector3(x + halfW + lip, y - halfH, z + 0.001f));
        AddAxisBox(frame, new Vector3(x - halfW - lip, y + halfH, z - rim),
                   new Vector3(x + halfW + lip, y + halfH + lip, z + 0.001f));
        AddAxisBox(frame, new Vector3(x - halfW - lip, y - halfH, z - rim),
                   new Vector3(x - halfW, y + halfH, z + 0.001f));
        AddAxisBox(frame, new Vector3(x + halfW, y - halfH, z - rim),
                   new Vector3(x + halfW + lip, y + halfH, z + 0.001f));
        frame.Into(pieces, Kind.VentFrame, Slot.Dash, -1, 0);
        var slot = new MeshBuilder();
        int a = slot.Add(new Vector3(x - halfW, y - halfH, z - slotRecess));
        int b = slot.Add(new Vector3(x + halfW, y - halfH, z - slotRecess));
        int c = slot.Add(new Vector3(x + halfW, y + halfH, z - slotRecess));
        int d = slot.Add(new Vector3(x - halfW, y + halfH, z - slotRecess));
        slot.Quad(a, b, c, d, -Vector3.UnitZ);
        slot.Into(pieces, Kind.Vent, Slot.Trim, -1, 0);
    }

    private static void AddDoorCards(CabinSpace space, IReadOnlyList<RowLayout> rows, List<Piece> pieces)
    {
        var o = space.O;
        var fit = space.Fit;
        int nDoors = o.Doors.Length;
        if (nDoors > 0)
        {
            for (int sideIndex = 0; sideIndex < 2; sideIndex++)
            {
                int side = sideIndex == 0 ? -1 : 1;
                for (int d = 0; d < nDoors; d++)
                {
                    var raw = o.Doors[d];
                    float sMid = (raw.Min(p => p.X) + raw.Max(p => p.X)) / 2f;
                    float belt = At(o.Belt, sMid);
                    float floor = space.FloorAt(ZOf(o, fit, sMid));
                    var clipped = ClipTop(raw, belt - 0.04f);
                    var card = Shrink(ClipBottom(clipped, floor + 0.03f), 0.93f);
                    if (card.Length < 3) continue;
                    float zMid = ZOf(o, fit, sMid);
                    var row = rows.OrderBy(r => MathF.Abs(r.Z - zMid)).First();
                    int doorIndex = sideIndex * nDoors + d;
                    AddCard(space, row, side, card, doorIndex, pieces);
                }
            }
            return;
        }
        // A body without opening doors (the van) still gets fixed side cards along its cab walls.
        var front = rows.First(r => r.Front);
        float zFront = space.WindscreenFootZ - 0.18f;
        float zRear = front.Z - 0.46f;
        float sA = SOfZ(o, fit, zRear), sB = SOfZ(o, fit, zFront);
        if (sB - sA < 0.15f) return;
        foreach (int side in new[] { -1, 1 })
        {
            float zMid = (zFront + zRear) / 2f;
            float floor = space.FloorAt(zMid);
            float y1 = At(o.Belt, (sA + sB) / 2f) - 0.025f;
            float y0 = MathF.Max(floor + 0.04f, MathF.Min(front.CushionTop + 0.04f, y1 - 0.07f));
            if (y1 - y0 < 0.07f) continue;
            var rect = new[] { new Vector2(sA, y0), new Vector2(sB, y0), new Vector2(sB, y1), new Vector2(sA, y1) };
            AddCard(space, front, side, rect, -1, pieces);
        }
    }

    private static Vector2[] ClipTop(Vector2[] poly, float yMax) => ClipY(poly, yMax, keepBelow: true);
    private static Vector2[] ClipBottom(Vector2[] poly, float yMin) => ClipY(poly, yMin, keepBelow: false);

    private static Vector2[] ClipY(Vector2[] poly, float edge, bool keepBelow)
    {
        var result = new List<Vector2>();
        bool Inside(Vector2 p) => keepBelow ? p.Y <= edge : p.Y >= edge;
        for (int i = 0; i < poly.Length; i++)
        {
            var a = poly[i];
            var c = poly[(i + 1) % poly.Length];
            bool ia = Inside(a), ic = Inside(c);
            if (ia) result.Add(a);
            if (ia != ic && MathF.Abs(c.Y - a.Y) > 1e-6f)
            {
                float t = (edge - a.Y) / (c.Y - a.Y);
                result.Add(new Vector2(a.X + (c.X - a.X) * t, edge));
            }
        }
        return result.ToArray();
    }

    private static Vector2[] Shrink(Vector2[] poly, float factor)
    {
        if (poly.Length < 3) return poly;
        var c = Vector2.Zero;
        foreach (var p in poly) c += p;
        c /= poly.Length;
        return poly.Select(p => c + (p - c) * factor).ToArray();
    }

    private static bool InPoly(Vector2[] poly, float x, float y)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            var a = poly[i];
            var b = poly[j];
            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    private static Vector2 SafePoint(Vector2[] poly, float x, float y)
    {
        if (InPoly(poly, x, y)) return new Vector2(x, y);
        var c = Vector2.Zero;
        foreach (var p in poly) c += p;
        c /= poly.Length;
        for (int k = 1; k <= 20; k++)
        {
            var p = Vector2.Lerp(new Vector2(x, y), c, k / 20f);
            if (InPoly(poly, p.X, p.Y)) return p;
        }
        return c;
    }

    private static void AddCard(CabinSpace space, RowLayout row, int side, Vector2[] poly, int door,
                                List<Piece> pieces)
    {
        var o = space.O;
        var fit = space.Fit;
        const float inset = 0.045f;
        var ordered = poly.ToArray();
        float area = 0f;
        for (int i = 0; i < ordered.Length; i++)
        {
            var c = ordered[(i + 1) % ordered.Length];
            area += ordered[i].X * c.Y - c.X * ordered[i].Y;
        }
        if (area < 0f) Array.Reverse(ordered);
        Vector3 CardPoint(float s, float y)
        {
            float z = ZOf(o, fit, s);
            float outer = space.SideAt(z, y);
            return new Vector3(side * MathF.Max(0.02f, outer - inset), y, z);
        }
        var b = new MeshBuilder();
        var at = new int[ordered.Length];
        for (int i = 0; i < ordered.Length; i++)
            at[i] = b.Add(CardPoint(ordered[i].X, ordered[i].Y));
        var outline = ordered.Select(p => new Point2(p.X, p.Y)).ToList();
        var tris = Polygons.Triangulate(outline);
        for (int t = 0; t + 2 < tris.Count; t += 3)
            b.Tri(at[tris[t]], at[tris[t + 1]], at[tris[t + 2]], new Vector3(-side, 0f, 0f));
        b.Into(pieces, Kind.DoorCard, Slot.Seat, door, side);

        float minS = ordered.Min(p => p.X), maxS = ordered.Max(p => p.X);
        float minY = ordered.Min(p => p.Y), maxY = ordered.Max(p => p.Y);
        float sMid = (minS + maxS) / 2f;
        float armY = maxY - minY > 0.10f
            ? Math.Clamp(row.CushionTop + 0.06f, minY + 0.05f, maxY - 0.05f)
            : (minY + maxY) / 2f;
        var armPt = SafePoint(ordered, sMid + 0.02f, armY);
        Vector3 inward = new Vector3(-side, 0f, 0f);
        float armLen = MathF.Min(0.55f, MathF.Max(0.18f, 0.60f * (maxS - minS)));
        Vector3 FittingPoint(float s, float y, float halfLenZ, float halfH)
        {
            float z = ZOf(o, fit, s);
            float minSide = float.MaxValue;
            for (int i = -2; i <= 2; i++)
                for (int j = -1; j <= 1; j++)
                {
                    float zz = z + halfLenZ * i / 2f;
                    float yy = Math.Clamp(y + halfH * j, minY, maxY);
                    minSide = MathF.Min(minSide, space.SideAt(zz, yy));
                }
            float x = side * MathF.Max(0.02f, minSide - inset);
            return new Vector3(x, y, z);
        }
        var armP = FittingPoint(armPt.X, armPt.Y, armLen / 2f, 0.03f);
        var arm = new MeshBuilder();
        AddRoundedBar(arm, armP, Vector3.UnitZ, Vector3.UnitY, inward, armLen, 0.055f, 0.068f, 0.002f, 6, 3f);
        arm.Into(pieces, Kind.ArmRest, Slot.Seat, door, side);

        var pullPt = SafePoint(ordered, armPt.X + armLen * 0.25f,
            MathF.Min(armPt.Y + 0.14f, maxY - 0.045f));
        var pullP = FittingPoint(pullPt.X, pullPt.Y, 0.08f, 0.02f);
        var pull = new MeshBuilder();
        AddRoundedBar(pull, pullP, Vector3.UnitZ, Vector3.UnitY, inward, 0.16f, 0.032f, 0.030f, 0.002f, 6, 3f);
        pull.Into(pieces, Kind.DoorPull, Slot.Dash, door, side);

        if (space.Year < 1990)
        {
            var crankPt = SafePoint(ordered, armPt.X - 0.14f, MathF.Max(minY + 0.05f, minY + (armPt.Y - minY) * 0.55f));
            var crankP = FittingPoint(crankPt.X, crankPt.Y, 0.04f, 0.025f);
            var crank = new MeshBuilder();
            AddOvalDisc(crank, crankP, inward, Vector3.UnitZ, Vector3.UnitY, 0.022f, 0.022f, 0.016f, 6);
            Vector3 hub = crankP + inward * 0.018f;
            AddTube(crank, hub, hub + Vector3.UnitZ * 0.060f - Vector3.UnitY * 0.016f, 0.010f, 0.013f, 6);
            crank.Into(pieces, Kind.WindowCrank, Slot.Dash, door, side);
        }
        else
        {
            var podPt = SafePoint(ordered, pullPt.X + 0.02f, pullPt.Y);
            var podP = FittingPoint(podPt.X, podPt.Y, 0.065f, 0.02f);
            var pod = new MeshBuilder();
            AddRoundedBar(pod, podP, Vector3.UnitZ, Vector3.UnitY, inward, 0.13f, 0.028f, 0.026f, 0.002f, 6, 3f);
            pod.Into(pieces, Kind.SwitchPod, Slot.Dash, door, side);
        }
    }

    internal static IReadOnlyList<RowLayout> RowLayouts(CabinSpace space)
    {
        var spec = space.Spec;
        int year = space.Year;
        float foot = space.WindscreenFootZ;
        var rows = new List<RowLayout>(2);
        var fr = spec.Front;
        float zF = foot - fr.BehindWindscreen;
        float minF = space.Fit.Rear.Z + CushionBack + 0.025f;
        float maxF = space.Fit.Front.Z - 0.025f - (fr.CushionLength - CushionBack);
        zF = Math.Clamp(zF, minF, maxF);
        zF = MathF.Min(zF, foot - 0.16f);
        float rearZ = 0f;
        if (spec.Rear is { } rr)
        {
            float zR = foot - rr.BehindWindscreen;
            float minR = space.Fit.Rear.Z + CushionBack + 0.12f;
            float maxR = space.Fit.Front.Z - 0.025f - (rr.CushionLength - CushionBack);
            zR = Math.Clamp(zR, minR, maxR);
            rearZ = zR;
            float rearFront = zR + rr.CushionLength - CushionBack;
            float frontBack = zF - Reach(fr);
            if (frontBack < rearFront + 0.04f)
            {
                float want = rearFront + 0.04f + Reach(fr);
                zF = Math.Clamp(MathF.Max(zF, want), minF, maxF);
                float allowed = zF - Reach(fr) - 0.04f - (rr.CushionLength - CushionBack);
                if (rearZ > allowed) rearZ = MathF.Max(minR, allowed);
            }
        }
        var frontRow = Plan(true, fr, zF);
        RowLayout? rearRow = spec.Rear is { } rearSpec ? Plan(false, rearSpec, rearZ) : null;
        // A baked outline can put the windscreen's top further back than a built body's: slide the front row back
        // under the roof until it has the same head room, sliding the rear row back ahead of it.
        if (spec.Rear is { } rr2)
        {
            float minRear = space.Fit.Rear.Z + CushionBack + 0.12f;
            for (int step = 0; step < 40 && frontRow.Headroom < 0.55f && zF > minF + 0.005f; step++)
            {
                float trialF = MathF.Max(minF, zF - 0.025f);
                float trialR = rearZ;
                float rearFront = trialR + rr2.CushionLength - CushionBack;
                float frontBack = trialF - Reach(fr);
                if (frontBack < rearFront + 0.04f)
                    trialR = MathF.Max(minRear, trialR - (rearFront + 0.04f - frontBack));
                rearFront = trialR + rr2.CushionLength - CushionBack;
                if (frontBack < rearFront + 0.04f) break;
                zF = trialF; rearZ = trialR;
                frontRow = Plan(true, fr, zF);
                rearRow = Plan(false, rr2, rearZ);
            }
        }
        else
        {
            for (int step = 0; step < 40 && frontRow.Headroom < 0.55f && zF > minF + 0.005f; step++)
            {
                zF = MathF.Max(minF, zF - 0.025f);
                frontRow = Plan(true, fr, zF);
            }
        }
        rows.Add(frontRow);
        if (spec.Rear != null && rearRow != null) rows.Add(rearRow);
        return rows;

        float Reach(CabinRow row)
            => CushionBack + MathF.Sin(SeatLean) * row.BackHeight + MathF.Cos(SeatLean) * row.BackThickness;

        RowLayout Plan(bool front, CabinRow row, float z)
        {
            float floor = space.FloorAt(z);
            float cushionTop = floor + row.HPoint;
            string kind = row.KindFor(year);
            float innerCushion = float.MaxValue;
            float zCushionRear = z - CushionBack;
            float zCushionFront = z + row.CushionLength - CushionBack;
            for (int zi = 0; zi <= 4; zi++)
            {
                float zz = zCushionRear + (zCushionFront - zCushionRear) * zi / 4f;
                for (int yi = 0; yi <= 4; yi++)
                {
                    float yy = floor + 0.035f + (cushionTop + 0.04f - floor - 0.035f) * yi / 4f;
                    innerCushion = MathF.Min(innerCushion, space.InnerHalfAt(zz, yy));
                }
            }
            float innerBack = float.MaxValue;
            float zBack = z - CushionBack - MathF.Sin(SeatLean) * row.BackHeight - MathF.Cos(SeatLean) * row.BackThickness;
            float yTop = cushionTop + row.BackHeight;
            for (int zi = 0; zi <= 4; zi++)
            {
                float zz = zBack + (zCushionRear - zBack) * zi / 4f;
                for (int yi = 0; yi <= 4; yi++)
                {
                    float yy = cushionTop + (yTop - cushionTop) * yi / 4f;
                    innerBack = MathF.Min(innerBack, space.InnerHalfAt(zz, yy));
                }
            }
            float inner = MathF.Max(0.18f, MathF.Min(innerCushion, innerBack));
            float width, offset = 0f;
            if (kind == "bucket")
            {
                width = MathF.Min(row.WidthFor(year), MathF.Max(0.30f, inner - 0.06f));
                float lo = width / 2f + 0.025f;
                float hi = MathF.Max(lo, inner - width / 2f - 0.025f);
                offset = Math.Clamp(MathF.Abs(spec.Wheel.Centre.X), lo, hi);
            }
            else
            {
                width = MathF.Min(row.WidthFor(year), MathF.Max(0.50f, 2f * inner - 0.04f));
                width = MathF.Min(width, MathF.Max(0.50f, 2f * inner - 0.04f));
            }
            float xWorst = kind == "bench" ? width * 0.5f : offset + width * 0.5f;
            xWorst = MathF.Max(0.05f, MathF.Min(xWorst, inner - 0.005f));
            float ceiling = float.MaxValue;
            float zLow = z - CushionBack - MathF.Sin(SeatLean) * row.BackHeight
                         - MathF.Cos(SeatLean) * row.BackThickness - 0.04f;
            for (int i = 0; i <= 4; i++)
            {
                float zz = zLow + (z + 0.05f - zLow) * i / 4f;
                ceiling = MathF.Min(ceiling, space.CeilingAt(xWorst, zz));
            }
            float headroom = ceiling - cushionTop;
            bool rests = row.HeadRestraintsFor(year);
            float head0 = rests ? 0.16f : 0f;
            float gap = rests ? 0.04f : 0f;
            float backH = MathF.Min(row.BackHeight, MathF.Max(0.20f, headroom - head0 - gap - 0.025f));
            float headH = rests ? MathF.Min(head0, MathF.Max(0.03f, headroom - backH - gap - 0.025f)) : 0f;
            float top = cushionTop + backH + (rests ? gap + headH : 0f);
            float limit = ceiling - 0.015f;
            if (top > limit)
            {
                float spare = MathF.Max(0.01f, limit - cushionTop);
                float factor = spare / MathF.Max(0.01f, backH + gap + headH);
                backH *= factor;
                headH *= factor;
                gap *= factor;
            }
            bool bucket = kind == "bucket";
            bool bolsters = bucket && year >= 1990 && spec.BolstersFor(year);
            bool pleats = spec.Pleats && !bolsters
                          && (year < 1990 || spec.Upholstery is "vinyl" or "leather" || spec.Name == "luxury");
            return new RowLayout(front, row, z, floor, width, offset, kind, rests, row.SplitBack, cushionTop,
                                 backH, headH, gap, headroom, bolsters, pleats, xWorst);
        }
    }

    private static void AddSeats(CabinSpace space, List<Piece> pieces)
    {
        foreach (var row in RowLayouts(space))
        {
            if (row.Kind == "bench")
            {
                AddCushion(pieces, row, 0f, row.Width);
                if (row.SplitBack && row.Width > 0.80f)
                {
                    const float split = 0.025f;
                    float each = (row.Width - split) / 2f;
                    AddBack(pieces, row, -(each / 2f + split / 2f), each);
                    AddBack(pieces, row, each / 2f + split / 2f, each);
                }
                else AddBack(pieces, row, 0f, row.Width);
                if (row.HeadRestraints && row.HeadHeight > 0.04f)
                {
                    float hrX = MathF.Min(row.Width / 2f - 0.14f, MathF.Max(0.08f, row.Width * 0.28f));
                    AddHeadRestraint(space, pieces, row, -hrX);
                    AddHeadRestraint(space, pieces, row, hrX);
                }
                AddRunners(pieces, row, new[] { -row.Width * 0.30f, row.Width * 0.30f });
            }
            else
            {
                foreach (float x in new[] { -row.Offset, row.Offset })
                {
                    AddCushion(pieces, row, x, row.Width);
                    AddBack(pieces, row, x, row.Width);
                    if (row.HeadRestraints && row.HeadHeight > 0.04f) AddHeadRestraint(space, pieces, row, x);
                }
                AddRunners(pieces, row,
                    new[] { -row.Offset - 0.11f, -row.Offset + 0.11f, row.Offset - 0.11f, row.Offset + 0.11f });
            }
        }
    }

    private static void AddCushion(List<Piece> pieces, RowLayout row, float x, float width)
    {
        float thickness = MathF.Max(0.06f, MathF.Min(row.Row.CushionThickness, row.CushionTop - row.Floor - 0.04f));
        float zCenter = row.Z - CushionBack + row.Row.CushionLength / 2f;
        AddPad(pieces, Kind.SeatCushion, Slot.Seat, new Vector3(x, row.CushionTop, zCenter),
               Vector3.UnitX, Vector3.UnitZ, Vector3.UnitY, width / 2f, row.Row.CushionLength / 2f, thickness,
               row.Pleats ? 8 : 4, 2, row.Bolsters, row.Pleats, 0.022f);
    }

    private static void AddBack(List<Piece> pieces, RowLayout row, float x, float width)
    {
        var v = new Vector3(0f, MathF.Cos(SeatLean), -MathF.Sin(SeatLean));
        var w = new Vector3(0f, MathF.Sin(SeatLean), MathF.Cos(SeatLean));
        var bottom = new Vector3(x, row.CushionTop - 0.02f, row.Z - CushionBack);
        var origin = bottom + v * (row.BackHeight / 2f);
        AddPad(pieces, Kind.SeatBack, Slot.Seat, origin, Vector3.UnitX, v, w, width / 2f, row.BackHeight / 2f,
               row.Row.BackThickness, row.Pleats ? 8 : 4, 3, row.Bolsters, row.Pleats, 0.020f);
    }

    private static void AddHeadRestraint(CabinSpace space, List<Piece> pieces, RowLayout row, float x)
    {
        var v = new Vector3(0f, MathF.Cos(SeatLean), -MathF.Sin(SeatLean));
        float backTopY = row.CushionTop - 0.02f + MathF.Cos(SeatLean) * row.BackHeight;
        float backTopZ = row.Z - CushionBack - MathF.Sin(SeatLean) * row.BackHeight;
        float bottom = backTopY + row.HeadGap;
        float y = bottom + row.HeadHeight / 2f;
        float inner = space.InnerHalfAt(backTopZ, bottom + row.HeadHeight / 2f);
        float headW = MathF.Min(0.26f, MathF.Max(0.12f, 2f * (inner - MathF.Abs(x) - 0.015f)));
        float depth = 0.09f;
        float front = backTopZ - 0.015f;
        AddPad(pieces, Kind.HeadRestraint, Slot.Seat, new Vector3(x, y, front),
               Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, headW / 2f, row.HeadHeight / 2f, depth,
               2, 2, false, false, 0.015f);
        var posts = new MeshBuilder();
        float zPost = front - depth * 0.55f;
        float xPost = headW * 0.28f;
        foreach (float sx in new[] { -xPost, xPost })
            AddTube(posts, new Vector3(x + sx, backTopY - 0.015f, zPost),
                    new Vector3(x + sx, bottom + 0.02f, zPost), 0.008f, 0.008f, 4);
        posts.Into(pieces, Kind.HeadRestraintPost, Slot.Dash, -1, 0);
    }

    private static void AddRunners(List<Piece> pieces, RowLayout row, IReadOnlyList<float> xs)
    {
        float thickness = MathF.Max(0.06f, MathF.Min(row.Row.CushionThickness, row.CushionTop - row.Floor - 0.04f));
        float y0 = row.Floor + 0.012f;
        float y1 = row.CushionTop - thickness - 0.004f;
        if (y1 <= y0 + 0.01f) return;
        float length = MathF.Min(row.Row.CushionLength * 0.75f, 0.42f);
        float zc = row.Z - CushionBack + length / 2f + 0.04f;
        foreach (float x in xs)
        {
            var b = new MeshBuilder();
            AddAxisBox(b, new Vector3(x - 0.017f, y0, zc - length / 2f),
                       new Vector3(x + 0.017f, y1, zc + length / 2f));
            b.Into(pieces, Kind.SeatRunner, Slot.Dash, -1, 0);
        }
    }

    private static void AddPad(List<Piece> pieces, Kind kind, Slot slot, Vector3 origin, Vector3 u, Vector3 v,
                               Vector3 w, float halfU, float halfV, float thickness, int nu, int nv,
                               bool bolsters, bool pleats, float edgeRound)
    {
        if (halfU < 0.005f || halfV < 0.005f || thickness < 0.005f) return;
        u = Vector3.Normalize(u);
        v = Vector3.Normalize(v);
        w = Vector3.Normalize(w);
        var b = new MeshBuilder();
        var top = new int[(nu + 1) * (nv + 1)];
        var bottom = new int[(nu + 1) * (nv + 1)];
        for (int j = 0; j <= nv; j++)
        {
            float fv = -1f + 2f * j / nv;
            for (int i = 0; i <= nu; i++)
            {
                float fu = -1f + 2f * i / nu;
                float au = MathF.Abs(fu), av = MathF.Abs(fv);
                float edge = edgeRound * (MathF.Pow(au, 6f) + MathF.Pow(av, 6f));
                float bolster = bolsters ? 0.040f * MathF.Pow(au, 3f) : 0f;
                float groove = 0f;
                if (pleats)
                    foreach (float c in new[] { -0.5f, 0f, 0.5f })
                        groove = MathF.Max(groove, MathF.Exp(-MathF.Pow((fu - c) / 0.10f, 2f)));
                float offset = -edge + bolster - (pleats ? 0.009f * groove : 0f);
                var p = origin + u * (fu * halfU) + v * (fv * halfV);
                top[j * (nu + 1) + i] = b.Add(p + w * offset);
                bottom[j * (nu + 1) + i] = b.Add(p - w * thickness);
            }
        }
        for (int j = 0; j < nv; j++)
            for (int i = 0; i < nu; i++)
            {
                int a = top[j * (nu + 1) + i], c = top[j * (nu + 1) + i + 1];
                int d = top[(j + 1) * (nu + 1) + i + 1], e = top[(j + 1) * (nu + 1) + i];
                b.Quad(a, c, d, e, w);
                int ba = bottom[j * (nu + 1) + i], bc = bottom[j * (nu + 1) + i + 1];
                int bd = bottom[(j + 1) * (nu + 1) + i + 1], be = bottom[(j + 1) * (nu + 1) + i];
                b.Quad(ba, bc, bd, be, -w);
            }
        for (int j = 0; j < nv; j++)
        {
            int t0 = top[j * (nu + 1)], t1 = top[(j + 1) * (nu + 1)];
            int b0 = bottom[j * (nu + 1)], b1 = bottom[(j + 1) * (nu + 1)];
            b.Quad(t0, t1, b1, b0, -u);
            int tr0 = top[j * (nu + 1) + nu], tr1 = top[(j + 1) * (nu + 1) + nu];
            int br0 = bottom[j * (nu + 1) + nu], br1 = bottom[(j + 1) * (nu + 1) + nu];
            b.Quad(tr0, tr1, br1, br0, u);
        }
        for (int i = 0; i < nu; i++)
        {
            int t0 = top[i], t1 = top[i + 1];
            int b0 = bottom[i], b1 = bottom[i + 1];
            b.Quad(t0, t1, b1, b0, -v);
            int tf0 = top[nv * (nu + 1) + i], tf1 = top[nv * (nu + 1) + i + 1];
            int bf0 = bottom[nv * (nu + 1) + i], bf1 = bottom[nv * (nu + 1) + i + 1];
            b.Quad(tf0, tf1, bf1, bf0, v);
        }
        b.Into(pieces, kind, slot, -1, 0);
    }
}
