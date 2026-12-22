using System.Globalization;
using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The rim styles (docs/GRAPHICS.md 7.4): each builds within a triangle budget and inside its tyre, declares the
/// spokes, slots, ribs or nuts it has, and is drawn the right way out; and a vehicle's id picks its rim from the
/// styles of its era and class.
/// </summary>
public class RimStylesTests
{
    private const float TyreRadius = 0.35f, RimRadius = 0.23f, Width = 0.25f;
    private const int Budget = 3000;

    public static IEnumerable<object[]> Styles() => new[]
    {
        RimKind.Rally, RimKind.Mag5, RimKind.Slot5, RimKind.DogDish, RimKind.Cover, RimKind.Mesh, RimKind.Spoke10,
        RimKind.Split5, RimKind.Wire, RimKind.Lug8, RimKind.BikeSpoke, RimKind.MotoCast, RimKind.MotoWire,
        RimKind.Budd,
    }.Select(k => new object[] { k });

    private static (float Radius, float Width, float Rim) SizeOf(RimKind kind) => kind switch
    {
        RimKind.BikeSpoke => (0.34f, 0.032f, 0.305f),
        RimKind.MotoCast or RimKind.MotoWire => (0.32f, 0.12f, 0.215f),
        _ => (TyreRadius, Width, RimRadius),
    };

    private static Wheels.Geometry Of(RimKind kind)
    {
        var (radius, width, rim) = SizeOf(kind);
        return Wheels.Geometry.Of(radius, width, rim, kind);
    }

    private static float Radius(Vector3 p) => MathF.Sqrt(p.Y * p.Y + p.Z * p.Z);

    private static IEnumerable<(Vector3 A, Vector3 B, Vector3 C, Vector3 NA, Vector3 NB, Vector3 NC)> Triangles(
        Vector3[] positions, Vector3[] normals, int[] indices)
    {
        for (int i = 0; i < indices.Length; i += 3)
            yield return (positions[indices[i]], positions[indices[i + 1]], positions[indices[i + 2]],
                          normals[indices[i]], normals[indices[i + 1]], normals[indices[i + 2]]);
    }

    private static IEnumerable<(Vector3 A, Vector3 B, Vector3 C, Vector3 NA, Vector3 NB, Vector3 NC)> Face(Wheels.Geometry g)
        => Triangles(g.RimPositions, g.RimNormals, g.RimIndices).Concat(Triangles(g.TrimPositions, g.TrimNormals, g.TrimIndices));

    [Theory]
    [MemberData(nameof(Styles))]
    public void A_style_builds_under_its_budget_with_whole_triangles(RimKind kind)
    {
        var g = Of(kind);
        Assert.Equal(0, g.RimIndices.Length % 3);
        Assert.Equal(0, g.TrimIndices.Length % 3);
        int triangles = (g.TyreIndices.Length + g.RimIndices.Length + g.TrimIndices.Length) / 3;
        Assert.InRange(triangles, 100, Budget);
        Assert.All(g.RimIndices.Concat(g.TrimIndices).Concat(g.TyreIndices), i => Assert.True(i >= 0));
        Assert.True(g.RimIndices.Max() < g.RimPositions.Length);
        if (g.TrimIndices.Length > 0) Assert.True(g.TrimIndices.Max() < g.TrimPositions.Length);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void A_style_stays_inside_its_rim_and_its_tyres_width(RimKind kind)
    {
        var (_, width, rim) = SizeOf(kind);
        var g = Of(kind);
        foreach (var p in g.RimPositions.Concat(g.TrimPositions))
        {
            Assert.True(Radius(p) <= rim + 0.0021f, $"{kind}: {Radius(p)} beyond the rim");
            Assert.True(MathF.Abs(p.X) <= 0.5f * width, $"{kind}: {p.X} outside the tyre's width");
        }
        // Reaching out to the rim's end, not drawn short of it.
        Assert.True(g.RimPositions.Concat(g.TrimPositions).Max(p => MathF.Abs(p.X)) > 0.45f * width);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void A_styles_normals_are_unit_and_agree_with_its_winding(RimKind kind)
    {
        var g = Of(kind);
        foreach (var (a, b, c, na, nb, nc) in Face(g))
        {
            foreach (var n in new[] { na, nb, nc }) Assert.InRange(n.Length(), 0.999f, 1.001f);
            var geometric = Vector3.Cross(b - a, c - a);
            Assert.True(geometric.Length() > 1e-8f, $"{kind} has a degenerate triangle");
            Assert.True(Vector3.Dot(Vector3.Normalize(geometric), na + nb + nc) > 0f, $"{kind} has a triangle inside out");
        }
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void A_styles_flat_faces_look_outward(RimKind kind)
    {
        // The pieces lying across the axle, at the end of the wheel, face away from its middle. A wire is seen from both
        // sides, so it is drawn facing both.
        if (kind is RimKind.Wire or RimKind.BikeSpoke or RimKind.MotoWire) return;
        int flat = 0;
        foreach (var (a, b, c, na, _, _) in Face(Of(kind)))
        {
            if (MathF.Abs(a.X - b.X) > 1e-6f || MathF.Abs(a.X - c.X) > 1e-6f || MathF.Abs(a.X) < 0.01f) continue;
            flat++;
            Assert.True(na.X * a.X > 0f, $"{kind}: a flat piece at x={a.X} faces inward");
        }
        Assert.True(flat > 20);
    }

    [Theory]
    [InlineData(RimKind.Rally, true)]
    [InlineData(RimKind.Mag5, true)]
    [InlineData(RimKind.Slot5, false)]
    [InlineData(RimKind.DogDish, true)]
    [InlineData(RimKind.Cover, false)]
    [InlineData(RimKind.Mesh, true)]
    [InlineData(RimKind.Spoke10, false)]
    [InlineData(RimKind.Split5, false)]
    [InlineData(RimKind.Wire, true)]
    [InlineData(RimKind.Lug8, true)]
    [InlineData(RimKind.BikeSpoke, false)]
    [InlineData(RimKind.MotoCast, false)]
    [InlineData(RimKind.MotoWire, false)]
    [InlineData(RimKind.Budd, true)]
    public void Only_a_style_with_a_second_finish_has_trim(RimKind kind, bool trimmed)
    {
        Assert.Equal(trimmed, Of(kind).TrimIndices.Length > 0);
        foreach (var plain in new[] { RimKind.Disc, RimKind.Alloy, RimKind.Steel })
            Assert.Empty(Wheels.Geometry.Of(TyreRadius, Width, RimRadius, plain).TrimIndices);
    }

    [Theory]
    [MemberData(nameof(Styles))]
    public void A_style_has_the_spokes_slots_ribs_or_nuts_it_declares(RimKind kind)
    {
        var layout = Wheels.Geometry.LayoutOf(kind)!.Value;
        var (_, _, rim) = SizeOf(kind);
        float r = rim + 0.002f;
        var g = Of(kind);
        // The outer side only: what a person looking at it sees (a laced wheel's other side is the same again).
        int found;
        if (layout.How == Wheels.Geometry.Probe.Ends)
        {
            var angles = g.RimPositions.Concat(g.TrimPositions)
                .Where(p => Radius(p) >= layout.Low * r && Radius(p) <= layout.High * r)
                .Select(p => MathF.Atan2(p.Z, p.Y)).OrderBy(a => a).ToArray();
            float gap = 0.3f * 2f * MathF.PI / layout.Count;
            found = 1 + Enumerable.Range(1, angles.Length - 1).Count(i => angles[i] - angles[i - 1] > gap);
            if (angles[0] + 2f * MathF.PI - angles[^1] <= gap) found--;
            // A laced wheel has both its flanges' spokes at the rim; the others' ends all lie on the outer side too.
            Assert.Equal(layout.Count, found);
            return;
        }
        var triangles = Face(g).Where(t => t.A.X > 0f && t.B.X > 0f && t.C.X > 0f).ToArray();
        const int Samples = 1440;
        float radius = layout.Low * r;
        var covered = new bool[Samples];
        for (int s = 0; s < Samples; s++)
        {
            float a = 2f * MathF.PI * s / Samples;
            var q = new Vector2(radius * MathF.Cos(a), radius * MathF.Sin(a));
            covered[s] = triangles.Any(t => Inside(q, t.A, t.B, t.C));
        }
        bool want = layout.How == Wheels.Geometry.Probe.Covered;
        found = 0;
        for (int s = 0; s < Samples; s++)
            if (covered[s] == want && covered[(s + Samples - 1) % Samples] != want) found++;
        Assert.Equal(layout.Count, found);
        if (layout.How == Wheels.Geometry.Probe.Open && layout.Count == 0) Assert.All(covered, c => Assert.True(c));
    }

    private static bool Inside(Vector2 q, Vector3 a, Vector3 b, Vector3 c)
    {
        static float Side(Vector2 p, Vector2 u, Vector2 v) => (p.X - v.X) * (u.Y - v.Y) - (u.X - v.X) * (p.Y - v.Y);
        Vector2 A = new(a.Y, a.Z), B = new(b.Y, b.Z), C = new(c.Y, c.Z);
        float d1 = Side(q, A, B), d2 = Side(q, B, C), d3 = Side(q, C, A);
        bool negative = d1 < 0f || d2 < 0f || d3 < 0f, positive = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(negative && positive);
    }

    [Fact]
    public void A_split_spoke_has_a_stem_of_five_that_forks_into_ten()
    {
        var g = Of(RimKind.Split5);
        var triangles = Face(g).Where(t => t.A.X > 0f && t.B.X > 0f && t.C.X > 0f).ToArray();
        int RunsAt(float fraction)
        {
            const int Samples = 1440;
            float radius = fraction * (RimRadius + 0.002f);
            bool On(int s)
            {
                float a = 2f * MathF.PI * ((s % Samples + Samples) % Samples) / Samples;
                var q = new Vector2(radius * MathF.Cos(a), radius * MathF.Sin(a));
                return triangles.Any(t => Inside(q, t.A, t.B, t.C));
            }
            return Enumerable.Range(0, Samples).Count(s => On(s) && !On(s - 1));
        }
        Assert.Equal(5, RunsAt(0.36f));
        Assert.Equal(10, RunsAt(0.78f));
    }

    [Fact]
    public void A_cover_has_its_ribs_standing_on_the_dish()
    {
        var g = Of(RimKind.Cover);
        // Each of the 48 ribs has eight top corners at one height (its top face and its two caps share them), above the dish's floor.
        float top = g.RimPositions.Where(p => p.X > 0f && Radius(p) > 0.33f * 0.232f && Radius(p) < 0.71f * 0.232f)
                                  .Max(p => p.X);
        Assert.Equal(48 * 8, g.RimPositions.Count(p => MathF.Abs(p.X - top) < 1e-5f && Radius(p) > 0.33f * 0.232f && Radius(p) < 0.71f * 0.232f));
    }

    [Fact]
    public void The_older_three_styles_are_as_they_were()
    {
        // Cody approved them: no trim, and the counts of the cast wheel's and the steel wheel's faces.
        foreach (var kind in new[] { RimKind.Disc, RimKind.Alloy, RimKind.Steel })
            Assert.Null(Wheels.Geometry.LayoutOf(kind));
    }

    // The rims a vehicle preset's livery carries.
    private static IReadOnlyList<Rim> RimsOf(string preset)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle));
        var built = MeasuredBody.For(preset, fit!.Value, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        return built!.Rims!;
    }

    [Fact]
    public void A_vehicle_wears_the_same_rim_whenever_and_wherever_it_is_asked()
    {
        var rims = RimsOf("i4_midsize");
        for (int id = 1; id <= 200; id++) Assert.Equal(Wheels.RimOf(rims, id), Wheels.RimOf(RimsOf("i4_midsize"), id));
        // Not one style for every id, and not a pick that moves with the paint's.
        Assert.True(Enumerable.Range(1, 200).Select(id => Wheels.RimOf(rims, id)!.Value.Kind).Distinct().Count() >= 3);
        Assert.Null(Wheels.RimOf(null, 5));
        Assert.Null(Wheels.RimOf(Array.Empty<Rim>(), 5));
    }

    [Theory]
    [InlineData("charger440", "Rally,Mag5,Slot5,DogDish,Alloy")]
    [InlineData("v8_muscle", "Rally,Mag5,Slot5,DogDish,Alloy")]
    [InlineData("v12", "Mesh,Split5,Spoke10")]
    [InlineData("i4_midsize", "Alloy,Spoke10,Split5")]
    [InlineData("i4_economy", "Alloy,Spoke10,Split5,Cover")]
    [InlineData("boxer4", "Alloy,Spoke10,Split5,Cover")]
    [InlineData("v8_flatplane", "Mesh,Split5,Spoke10")]
    [InlineData("w16", "Mesh,Split5,Spoke10")]
    [InlineData("pickup_v8", "Lug8,Alloy")]
    [InlineData("duramax_compound", "Lug8,Alloy")]
    [InlineData("police_interceptor", "DogDish")]
    [InlineData("police_v8", "DogDish")]
    [InlineData("school_bus", "Steel")]
    [InlineData("transit_bus", "Steel")]
    [InlineData("mail_truck", "Steel")]
    public void A_class_gets_only_the_styles_of_its_era(string preset, string allowed)
    {
        var kinds = allowed.Split(',').Select(Enum.Parse<RimKind>).ToHashSet();
        var rims = RimsOf(preset);
        var picked = Enumerable.Range(1, 600).Select(id => Wheels.RimOf(rims, id)!.Value.Kind).ToList();
        Assert.All(picked, k => Assert.Contains(k, kinds));
        // Every style listed is worn by some vehicle, rare ones too.
        Assert.Equal(kinds.Count, picked.Distinct().Count());
        if (preset is "i4_economy" or "boxer4")
            Assert.InRange(picked.Count(k => k == RimKind.Alloy) / 600f, 0.4f, 0.6f);
        if (preset is "pickup_v8" or "duramax_compound")
            Assert.True(picked.Count(k => k == RimKind.Lug8) > 600 / 2);
    }

    /// <summary>
    /// Writes each style's tyre, rim and trim as OBJ files for a render, when OPENFPS_WHEEL_OBJ names a folder; it asserts
    /// nothing else, so it does nothing in a run without it.
    /// </summary>
    [Fact]
    public void WriteTheWheelsForARender()
    {
        string? dir = System.Environment.GetEnvironmentVariable("OPENFPS_WHEEL_OBJ");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        foreach (var kind in Enum.GetValues<RimKind>())
        {
            var (radius, width, rim) = SizeOf(kind);
            var g = Wheels.Geometry.Of(radius, width, rim, kind);
            using var w = new StreamWriter(Path.Combine(dir, kind + ".obj"));
            int at = 1;
            void Part(string name, Vector3[] p, Vector3[] n, int[] idx)
            {
                if (idx.Length == 0) return;
                w.WriteLine("o " + name);
                foreach (var v in p) w.WriteLine(string.Create(CultureInfo.InvariantCulture, $"v {v.X} {v.Y} {v.Z}"));
                foreach (var v in n) w.WriteLine(string.Create(CultureInfo.InvariantCulture, $"vn {v.X} {v.Y} {v.Z}"));
                for (int i = 0; i < idx.Length; i += 3)
                    w.WriteLine($"f {idx[i] + at}//{idx[i] + at} {idx[i + 1] + at}//{idx[i + 1] + at} {idx[i + 2] + at}//{idx[i + 2] + at}");
                at += p.Length;
            }
            Part("tyre", g.TyrePositions, g.TyreNormals, g.TyreIndices);
            Part("rim", g.RimPositions, g.RimNormals, g.RimIndices);
            Part("trim", g.TrimPositions, g.TrimNormals, g.TrimIndices);
        }
    }
}
