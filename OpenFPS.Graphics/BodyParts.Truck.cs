using System.Numerics;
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
            AddOvalDisc(b, p + n * 0.002f, n, wide, tall, 0.038f, 0.020f, 0.012f, 8);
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
            AddTube(b, p0 + n0 * 0.006f, p0 + n0 * 0.038f, 0.012f, 0.012f, 6);
            AddTube(b, p1 + n1 * 0.006f, p1 + n1 * 0.038f, 0.012f, 0.012f, 6);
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
