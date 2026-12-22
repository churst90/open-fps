using System.Numerics;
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

        public CabinSpace(Outline o, Fit fit, CabinFigure spec, int year)
        {
            O = o;
            Fit = fit;
            Spec = spec;
            Year = year;
            Across = fit.Width / o.Width;
        }

        public float WindscreenFootZ => ZOf(O, Fit, O.Windscreen.Y);
        public float WindscreenTopZ => ZOf(O, Fit, O.Windscreen.X);
        public float CabinRearZ => ZOf(O, Fit, O.BackWindow.X);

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
        => o.Cabin != "" && Cabins.TryGetValue(o.Cabin, out var spec) ? new CabinSpace(o, fit, spec, o.Year) : null;

    private static void AddCabin(Outline o, Fit fit, List<Piece> pieces)
    {
        if (SpaceOf(o, fit) is not { } space) return;
        AddSeats(space, pieces);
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
        rows.Add(Plan(true, fr, zF));
        if (spec.Rear is { } rear) rows.Add(Plan(false, rear, rearZ));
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
