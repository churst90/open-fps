using System.Numerics;
using OpenFPS.Geometry;
using static OpenFPS.Graphics.MeasuredBody;

namespace OpenFPS.Graphics;

// The cab and chassis of the tractor unit (docs/VEHICLE_FLEET.md step 9): the 1980s long-nosed conventional's
// visor, split-screen divider, roof markers, grab handles and steps; its frame, tanks, fifth wheel, stack and
// air cleaner follow behind the cab and are built here too.
internal static partial class BodyParts
{
    private static void AddTruck(Outline o, Fit fit, List<Piece> pieces)
    {
        AddTruckCab(o, fit, pieces);
        AddTruckChassis(o, fit, pieces);
    }

    private static void AddTruckCab(Outline o, Fit fit, List<Piece> pieces)
    {
        AddTruckVisor(o, fit, pieces);
        if (o.Year < 1990) AddTruckWindscreenDivider(o, fit, pieces);
        AddTruckMarkers(o, fit, pieces);
        AddTruckGrabHandles(o, fit, pieces);
        AddTruckSteps(o, fit, pieces);
    }

    private static void AddBox(MeshBuilder b, Vector3 min, Vector3 max)
    {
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


    private static void AddCylinderZ(MeshBuilder b, Vector3 centre, float radius, float length, int sides, bool caps = true)
    {
        float z0 = centre.Z - length / 2f, z1 = centre.Z + length / 2f;
        var a = new int[sides];
        var c = new int[sides];
        for (int k = 0; k < sides; k++)
        {
            float ang = 2f * MathF.PI * k / sides;
            float x = radius * MathF.Cos(ang), y = radius * MathF.Sin(ang);
            a[k] = b.Add(new Vector3(centre.X + x, centre.Y + y, z0));
            c[k] = b.Add(new Vector3(centre.X + x, centre.Y + y, z1));
        }
        for (int k = 0; k < sides; k++)
        {
            int n = (k + 1) % sides;
            float mid = (k + 0.5f) * 2f * MathF.PI / sides;
            var radial = new Vector3(MathF.Cos(mid), MathF.Sin(mid), 0f);
            b.Quad(a[k], a[n], c[n], c[k], radial);
        }
        if (!caps) return;
        int back = b.Add(new Vector3(centre.X, centre.Y, z0)), front = b.Add(new Vector3(centre.X, centre.Y, z1));
        for (int k = 0; k < sides; k++)
        {
            int n = (k + 1) % sides;
            b.Tri(back, a[k], a[n], -Vector3.UnitZ);
            b.Tri(front, c[k], c[n], Vector3.UnitZ);
        }
    }

    private static void AddCylinderY(MeshBuilder b, Vector3 centre, float radius, float y0, float y1, int sides)
    {
        var a = new int[sides];
        var c = new int[sides];
        for (int k = 0; k < sides; k++)
        {
            float ang = 2f * MathF.PI * k / sides;
            float x = radius * MathF.Cos(ang), z = radius * MathF.Sin(ang);
            a[k] = b.Add(new Vector3(centre.X + x, y0, centre.Z + z));
            c[k] = b.Add(new Vector3(centre.X + x, y1, centre.Z + z));
        }
        for (int k = 0; k < sides; k++)
        {
            int n = (k + 1) % sides;
            float mid = (k + 0.5f) * 2f * MathF.PI / sides;
            var radial = new Vector3(MathF.Cos(mid), 0f, MathF.Sin(mid));
            b.Quad(a[k], a[n], c[n], c[k], radial);
        }
        int back = b.Add(new Vector3(centre.X, y0, centre.Z)), front = b.Add(new Vector3(centre.X, y1, centre.Z));
        for (int k = 0; k < sides; k++)
        {
            int n = (k + 1) % sides;
            b.Tri(back, a[k], a[n], -Vector3.UnitY);
            b.Tri(front, c[k], c[n], Vector3.UnitY);
        }
    }

    private static void AddTorusZ(MeshBuilder b, Vector3 centre, float major, float minor, int around = 10, int tube = 4)
    {
        var ring = new int[around, tube];
        for (int i = 0; i < around; i++)
        {
            float u = 2f * MathF.PI * i / around;
            float cu = MathF.Cos(u), su = MathF.Sin(u);
            for (int j = 0; j < tube; j++)
            {
                float v = 2f * MathF.PI * j / tube;
                float r = major + minor * MathF.Cos(v);
                ring[i, j] = b.Add(centre + new Vector3(r * cu, r * su, minor * MathF.Sin(v)));
            }
        }
        for (int i = 0; i < around; i++)
        {
            int ni = (i + 1) % around;
            float u = 2f * MathF.PI * (i + 0.5f) / around;
            for (int j = 0; j < tube; j++)
            {
                int nj = (j + 1) % tube;
                float v = 2f * MathF.PI * (j + 0.5f) / tube;
                var hint = new Vector3(MathF.Cos(v) * MathF.Cos(u), MathF.Cos(v) * MathF.Sin(u), MathF.Sin(v));
                b.Quad(ring[i, j], ring[ni, j], ring[ni, nj], ring[i, nj], hint);
            }
        }
    }

    private static void AddTruckChassis(Outline o, Fit fit, List<Piece> pieces)
    {
        // Frame rails: 34 in overall width (0.8636 m), 10 5/8 in high (0.2699 m), 3.45 in flange (0.0876 m),
        // from the rear of the frame to the front bumper area (Peterbilt HD Body Builder Manual 2015).
        const float railOuter = 0.4318f, railFlange = 0.0876f, frameBottom = 0.756f, frameTop = 1.0259f;
        foreach (int side in new[] { -1, 1 })
        {
            var b = new MeshBuilder();
            float x0 = side > 0 ? railOuter - railFlange : -railOuter;
            float x1 = side > 0 ? railOuter : -railOuter + railFlange;
            AddBox(b, new Vector3(x0, frameBottom, -4.18f), new Vector3(x1, frameTop, 3.85f));
            b.Into(pieces, Kind.FrameRail, Slot.Trim, -1, side);
        }
        foreach (float z in new[] { -1.05f, -2.35f, -3.65f })
        {
            var b = new MeshBuilder();
            AddBox(b, new Vector3(-0.40f, 0.98f, z - 0.05f), new Vector3(0.40f, frameTop, z + 0.05f));
            b.Into(pieces, Kind.FrameRail, Slot.Trim, -1, 0);
        }

        // Deck plate on the frame behind the sleeper; the aluminium diamond plate is ESTIMATED 2.3 cm thick.
        {
            var b = new MeshBuilder();
            AddBox(b, new Vector3(-railOuter, 1.122f, -4.15f), new Vector3(railOuter, 1.145f, -0.30f));
            b.Into(pieces, Kind.DeckPlate, Slot.Chrome, -1, 0);
        }

        // Fifth wheel: a cast steel horseshoe plate, top 1.1938 m (47 in, docs/TRAILER.md), with the kingpin
        // throat opening to the rear; 1.00 x 1.16 m plate and 48.8 mm thickness are ESTIMATES.
        {
            float zc = -2.627f, yTop = 1.1938f, yBot = 1.145f;
            var poly = new List<Point2>
            {
                new(-0.50f, -0.56f), new(-0.50f, 0.00f), new(-0.44f, 0.32f), new(-0.24f, 0.52f),
                new(0.00f, 0.60f), new(0.24f, 0.52f), new(0.44f, 0.32f), new(0.50f, 0.00f),
                new(0.50f, -0.56f), new(0.20f, -0.56f), new(0.00f, -0.02f), new(-0.20f, -0.56f),
            };
            var tri = Polygons.Triangulate(poly);
            var b = new MeshBuilder();
            var top = new int[poly.Count];
            var bot = new int[poly.Count];
            for (int i = 0; i < poly.Count; i++)
            {
                top[i] = b.Add(new Vector3((float)poly[i].X, yTop, zc + (float)poly[i].Y));
                bot[i] = b.Add(new Vector3((float)poly[i].X, yBot, zc + (float)poly[i].Y));
            }
            for (int i = 0; i + 2 < tri.Count; i += 3)
            {
                b.Tri(top[tri[i]], top[tri[i + 1]], top[tri[i + 2]], Vector3.UnitY);
                b.Tri(bot[tri[i]], bot[tri[i + 1]], bot[tri[i + 2]], -Vector3.UnitY);
            }
            for (int i = 0; i < poly.Count; i++)
            {
                int j = (i + 1) % poly.Count;
                float px0 = (float)poly[i].X, pz0 = (float)poly[i].Y;
                float px1 = (float)poly[j].X, pz1 = (float)poly[j].Y;
                var n = new Vector3(pz1 - pz0, 0f, -(px1 - px0));
                if (n.X * (px0 + px1) + n.Z * (pz0 + pz1) < 0f) n = -n;
                n = Vector3.Normalize(n);
                b.Quad(bot[i], bot[j], top[j], top[i], n);
            }
            b.Into(pieces, Kind.FifthWheel, Slot.Trim, -1, 0);
            foreach (int side in new[] { -1, 1 })
            {
                var m = new MeshBuilder();
                float x = side * 0.30f;
                AddBox(m, new Vector3(x - 0.05f, frameTop, zc - 0.35f), new Vector3(x + 0.05f, yBot, zc + 0.28f));
                m.Into(pieces, Kind.FifthWheelBracket, Slot.Trim, -1, side);
            }
        }

        // Round aluminium fuel tanks under each door: 24.5 in diameter, 100 US gal and 50 in long, 0.32 m clear
        // of the road; their straps and filler cap are ESTIMATES.
        const float tankR = 0.31115f, tankLength = 1.270f, tankZ = 1.850f, tankY = 0.631f;
        foreach (int side in new[] { -1, 1 })
        {
            float cx = side * 0.795f;
            var b = new MeshBuilder();
            AddCylinderZ(b, new Vector3(cx, tankY, tankZ), tankR, tankLength, 16);
            // Filler neck and cap on top toward the front of the tank.
            AddCylinderY(b, new Vector3(cx + side * 0.03f, tankR, tankZ + 0.45f), 0.040f, tankY + tankR - 0.01f, tankY + tankR + 0.035f, 8);
            b.Into(pieces, Kind.FuelTank, Slot.Chrome, -1, side);
            foreach (float dz in new[] { -0.42f, 0.42f })
            {
                var s = new MeshBuilder();
                AddCylinderZ(s, new Vector3(cx, tankY, tankZ + dz), tankR + 0.008f, 0.040f, 12, caps: false);
                s.Into(pieces, Kind.TankStrap, Slot.Trim, -1, side);
            }
        }

        // Two steel air reservoirs under the frame: 12 in diameter x 29.5 in (Tramec Sloan / Automann).
        foreach (int side in new[] { -1, 1 })
        {
            var b = new MeshBuilder();
            AddCylinderZ(b, new Vector3(side * 0.22f, 0.64f, 0.45f), 0.1524f, 0.7493f, 12);
            b.Into(pieces, Kind.AirTank, Slot.Trim, -1, side);
        }

        // Battery box on the left, 18 in long behind the cab (Kenworth manual); the width and height are
        // ESTIMATES.
        {
            var b = new MeshBuilder();
            AddBox(b, new Vector3(-1.10f, 0.52f, 0.30f), new Vector3(-0.72f, 0.90f, 0.76f));
            b.Into(pieces, Kind.BatteryBox, Slot.Trim, -1, -1);
        }

        // The vertical exhaust stack behind the sleeper at the profile's ExhaustOffsetZ and top at its
        // ExhaustHeight; 5 in pipe and 7 in heat shield are ESTIMATES.
        {
            float z = o.StackZ, x = 0.86f;
            float top = o.StackHeight > 0f ? o.StackHeight : 4.0f;
            var b = new MeshBuilder();
            AddCylinderY(b, new Vector3(x, 0f, z), 0.064f, 1.02f, top, 12);
            AddCylinderY(b, new Vector3(x, 0f, z), 0.088f, 1.20f, 2.60f, 8);
            b.Into(pieces, Kind.ExhaustStack, Slot.Chrome, -1, 1);
        }

        // Cylindrical air cleaner beside the right side of the cowl: 0.30 m diameter and 0.72 m long, chosen
        // from period conventional layouts (ESTIMATE).
        {
            var b = new MeshBuilder();
            AddCylinderZ(b, new Vector3(0.93f, 1.98f, 3.14f), 0.15f, 0.72f, 12);
            b.Into(pieces, Kind.AirCleaner, Slot.Chrome, -1, 1);
        }

        // Three coiled lines (red and blue air, black electrical) clipped to the back of the cab: 12 ft coils
        // and an estimated 0.15 m coil diameter.
        float backZ = -0.296f;
        var coils = new (float X, float Y, float R)[] { (-0.44f, 1.55f, 0.085f), (-0.18f, 1.63f, 0.075f), (0.08f, 1.50f, 0.062f) };
        foreach (var (cx, cy, cr) in coils)
        {
            var b = new MeshBuilder();
            AddTorusZ(b, new Vector3(cx, cy, backZ), cr, 0.018f, 8, 3);
            AddCylinderY(b, new Vector3(cx, 0f, backZ), 0.012f, cy + cr, 1.92f, 4);
            AddBox(b, new Vector3(cx - 0.028f, cy - cr - 0.06f, backZ - 0.020f),
                      new Vector3(cx + 0.028f, cy - cr - 0.01f, backZ + 0.020f));
            b.Into(pieces, Kind.Gladhand, Slot.Rubber, -1, 0);
        }

        // Rubber mud flaps behind the drive tandem, 0.60 m wide and 0.82 m tall, 0.22 m clear of the road
        // (the size is an ESTIMATE).
        foreach (int side in new[] { -1, 1 })
        {
            var b = new MeshBuilder();
            float cx = side * 0.92f;
            AddBox(b, new Vector3(cx - 0.30f, 0.22f, -4.206f), new Vector3(cx + 0.30f, 1.04f, -4.194f));
            b.Into(pieces, Kind.MudFlap, Slot.Rubber, -1, side);
        }

        // Quarter fenders over the upper rear of the drive tandem, steel or black composite, 0.60 m radius
        // and 0.62 m wide (ESTIMATE).
        foreach (int side in new[] { -1, 1 })
        {
            var b = new MeshBuilder();
            float x0 = side > 0 ? 0.61f : -1.23f, x1 = side > 0 ? 1.23f : -0.61f;
            const float rOut = 0.60f, rIn = 0.575f, axleZ = -3.648f, hubY = 0.507f;
            const int segs = 6;
            float t0 = 70f * MathF.PI / 180f, t1 = 165f * MathF.PI / 180f;
            Vector3 P(float x, float r, float theta) => new(x, hubY + r * MathF.Sin(theta), axleZ + r * MathF.Cos(theta));
            for (int i = 0; i < segs; i++)
            {
                float a0 = t0 + (t1 - t0) * i / segs, a1 = t0 + (t1 - t0) * (i + 1) / segs;
                var radial0 = new Vector3(0f, MathF.Sin(a0), MathF.Cos(a0));
                var radial1 = new Vector3(0f, MathF.Sin(a1), MathF.Cos(a1));
                var radialMid = Vector3.Normalize(radial0 + radial1);
                var edge = Vector3.Cross(radial0, Vector3.UnitX);
                if (edge.Z * MathF.Cos(a0) < 0f) edge = -edge;
                b.Quad(b.Add(P(x0, rOut, a0)), b.Add(P(x1, rOut, a0)), b.Add(P(x1, rOut, a1)), b.Add(P(x0, rOut, a1)), radialMid);
                b.Quad(b.Add(P(x0, rIn, a0)), b.Add(P(x0, rIn, a1)), b.Add(P(x1, rIn, a1)), b.Add(P(x1, rIn, a0)), -radialMid);
                b.Quad(b.Add(P(x1, rIn, a0)), b.Add(P(x1, rOut, a0)), b.Add(P(x1, rOut, a1)), b.Add(P(x1, rIn, a1)), Vector3.UnitX);
                b.Quad(b.Add(P(x0, rIn, a0)), b.Add(P(x0, rIn, a1)), b.Add(P(x0, rOut, a1)), b.Add(P(x0, rOut, a0)), -Vector3.UnitX);
            }
            var nStart = Vector3.Cross(Vector3.UnitX, new Vector3(0f, MathF.Cos(t0), -MathF.Sin(t0)));
            var nEnd = Vector3.Cross(Vector3.UnitX, new Vector3(0f, MathF.Cos(t1), -MathF.Sin(t1)));
            b.Quad(b.Add(P(x0, rIn, t0)), b.Add(P(x1, rIn, t0)), b.Add(P(x1, rOut, t0)), b.Add(P(x0, rOut, t0)), nStart);
            b.Quad(b.Add(P(x0, rIn, t1)), b.Add(P(x0, rOut, t1)), b.Add(P(x1, rOut, t1)), b.Add(P(x1, rIn, t1)), nEnd);
            b.Into(pieces, Kind.QuarterFender, Slot.Trim, -1, side);
        }
    }

    // A roof sun visor above the flat split screen: a curved thin shell across the cab's width, standing
    // ahead of the screen (its size is an ESTIMATE from period conventional trucks).
    private static void AddTruckVisor(Outline o, Fit fit, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        const int spans = 8;
        float half = MathF.Min(TopHalf(o, 6.01f, across) - 0.04f, 1.02f);
        var b = new MeshBuilder();
        var rearTop = new int[spans + 1];
        var rearBottom = new int[spans + 1];
        var frontTop = new int[spans + 1];
        var frontBottom = new int[spans + 1];
        float zRear = ZOf(o, fit, 6.005f) - 0.01f, zFront = zRear + 0.20f;
        for (int i = 0; i <= spans; i++)
        {
            float x = -half + 2f * half * i / spans;
            float y = TopPoint(o, fit, across, 6.005f, x).Y + 0.010f;
            rearTop[i] = b.Add(new(x, y, zRear));
            rearBottom[i] = b.Add(new(x, y - 0.018f, zRear));
            frontTop[i] = b.Add(new(x, y - 0.070f, zFront));
            frontBottom[i] = b.Add(new(x, y - 0.088f, zFront));
        }
        for (int i = 0; i < spans; i++)
        {
            b.Quad(rearTop[i], rearTop[i + 1], frontTop[i + 1], frontTop[i], Vector3.UnitY);
            b.Quad(rearBottom[i], frontBottom[i], frontBottom[i + 1], rearBottom[i + 1], -Vector3.UnitY);
            b.Quad(frontBottom[i], frontBottom[i + 1], frontTop[i + 1], frontTop[i], Vector3.UnitZ);
            b.Quad(rearBottom[i], rearTop[i], rearTop[i + 1], rearBottom[i + 1], -Vector3.UnitZ);
        }
        b.Quad(rearBottom[0], frontBottom[0], frontTop[0], rearTop[0], -Vector3.UnitX);
        b.Quad(rearBottom[spans], rearTop[spans], frontTop[spans], frontBottom[spans], Vector3.UnitX);
        b.Into(pieces, Kind.SunVisor, Slot.Chrome, -1, 0);
    }

    // The split windscreen's centre strip: the 1980s body has two flat panes divided by a bright bar.
    private static void AddTruckWindscreenDivider(Outline o, Fit fit, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        var path = new List<(Vector3 P, Vector3 N)>();
        const int steps = 6;
        float s0 = o.Windscreen.X + 0.03f, s1 = o.Windscreen.Y - 0.025f;
        for (int i = 0; i <= steps; i++)
        {
            float s = s0 + (s1 - s0) * i / steps;
            path.Add((TopPoint(o, fit, across, s, 0f), TopNormal(o, fit, across, s, 0f)));
        }
        var b = new MeshBuilder();
        AddStrip(b, path, closed: false, 0.028f, 0.006f);
        b.Into(pieces, Kind.WindshieldDivider, Slot.Chrome, -1, 0);
    }

    // FMVSS 108 roof identification and clearance lamps: three centre identification lamps at 0.24 m (9.4 in)
    // spacing (6 to 12 in allowed) and two clearance lamps near the roof edges, all amber (S5.1.3).
    private static void AddTruckMarkers(Outline o, Fit fit, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        float s = o.Windscreen.X - 0.055f;
        foreach (float x in new[] { -0.94f, -0.24f, 0f, 0.24f, 0.94f })
        {
            var p = TopPoint(o, fit, across, s, x);
            var n = TopNormal(o, fit, across, s, x);
            var wide = Vector3.Normalize(Vector3.UnitX - n * n.X);
            var tall = Vector3.Normalize(Vector3.Cross(n, wide));
            var b = new MeshBuilder();
            AddOvalDisc(b, p + n * 0.002f, n, wide, tall, 0.038f, 0.020f, 0.012f, 6);
            b.Into(pieces, Kind.RoofMarker, Slot.Indicator, -1, 0);
        }
    }

    // Chrome cab grab handles on the A-pillars beside the screen, with two short feet each.
    private static void AddTruckGrabHandles(Outline o, Fit fit, List<Piece> pieces)
    {
        float across = fit.Width / o.Width;
        const float s = 6.19f, y0 = 1.55f, y1 = 2.38f;
        foreach (int side in new[] { -1, 1 })
        {
            var p0 = SidePoint(o, fit, across, side, s, y0);
            var p1 = SidePoint(o, fit, across, side, s, y1);
            var n0 = SideNormal(o, fit, across, side, s, y0);
            var n1 = SideNormal(o, fit, across, side, s, y1);
            var b = new MeshBuilder();
            AddTube(b, p0 + n0 * 0.006f, p0 + n0 * 0.038f, 0.012f, 0.012f, 4);
            AddTube(b, p1 + n1 * 0.006f, p1 + n1 * 0.038f, 0.012f, 0.012f, 4);
            AddTube(b, p0 + n0 * 0.040f, p1 + n1 * 0.040f, 0.014f, 0.014f, 6);
            b.Into(pieces, Kind.GrabHandle, Slot.Chrome, -1, side);
        }
    }

    // Two cab steps each side, ahead of the fuel tank and behind the steer tyre (positions are ESTIMATES from
    // conventional truck layouts; step sizes are typical 0.30 m x 0.26 m treads).
    private static void AddTruckSteps(Outline o, Fit fit, List<Piece> pieces)
    {
        foreach (int side in new[] { -1, 1 })
            foreach (float y in new[] { 0.52f, 0.84f })
            {
                var b = new MeshBuilder();
                float x0 = side > 0 ? 0.72f : -1.04f, x1 = side > 0 ? 1.04f : -0.72f;
                AddBox(b, new Vector3(x0, y, 2.57f), new Vector3(x1, y + 0.035f, 2.83f));
                b.Into(pieces, Kind.CabStep, Slot.Chrome, -1, side);
            }
    }
}
