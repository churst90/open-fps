using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The measured bodies (docs/GRAPHICS.md 7.4, step 8): each builds on its vehicle, inside its size, its arches over
/// the physics' own wheels, its outline's surfaces in their slots, wound outward, and painted in its livery.
/// </summary>
public class MeasuredBodyTests
{
    public static TheoryData<string> Presets => new() { "charger440", "police_interceptor", "police_v8" };

    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit) Build(string preset)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle));
        Assert.NotNull(fit);
        var built = MeasuredBody.For(preset, fit.Value, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        Assert.NotNull(built);
        return (built, fit.Value);
    }

    [Theory, MemberData(nameof(Presets))]
    public void A_measured_car_can_be_parked(string preset)
    {
        // The Charger is in no city traffic; /spawn vehicle is how anyone sees it.
        Assert.True(OpenFPS.Server.Editor.WorldEditor.KnownVehicle(preset));
    }

    [Theory, MemberData(nameof(Presets))]
    public void A_body_is_its_vehicles_length_and_width_and_its_own_height(string preset)
    {
        var (body, fit) = Build(preset);
        var mesh = body.Mesh;
        // The bumpers and lamps stand a few centimetres proud of the ends.
        Assert.InRange(mesh.BoundsMax.Z - fit.Length / 2f, 0f, 0.05f);
        Assert.InRange(-fit.Length / 2f - mesh.BoundsMin.Z, 0f, 0.05f);
        Assert.InRange(mesh.BoundsMax.X, fit.Width / 2f - 0.02f, fit.Width / 2f);
        Assert.Equal(-mesh.BoundsMax.X, mesh.BoundsMin.X, 3);
        float height = MeasuredBody.Bodies[preset == "charger440" ? "coupe1969" : "saloon2011"].Height;
        Assert.Equal(height, mesh.BoundsMax.Y, 3);
        Assert.InRange(mesh.BoundsMin.Y, 0.15f, 0.3f);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_triangle_faces_out(string preset)
    {
        // The loft is closed, so a point just off a triangle's front is outside it (its winding number 0) and one
        // just behind is inside (1). The fittings are boxes of their own, and the inside faces the other way; both
        // are left out.
        var (body, _) = Build(preset);
        var m = body.Mesh;
        var loft = Enumerable.Range(0, m.TriangleCount).Where(t => !IsFitting(m.TriangleSurface[t]))
                             .Select(t => (A: m.Vertices[m.Indices[t * 3]], B: m.Vertices[m.Indices[t * 3 + 1]], C: m.Vertices[m.Indices[t * 3 + 2]]))
                             .ToList();
        var wrong = new List<string>();
        for (int t = 0; t < loft.Count; t += 7)
        {
            var (a, b, c) = loft[t];
            var n = Vector3.Cross(b - a, c - a);
            if (n.LengthSquared() < 1e-12f) continue;
            n = Vector3.Normalize(n);
            var centre = (a + b + c) / 3f;
            double outside = Winding(loft, centre + n * 0.002f), inside = Winding(loft, centre - n * 0.002f);
            if (outside > 0.5 || inside < 0.5) wrong.Add($"{centre} n {n}: {outside:F2} / {inside:F2}");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} faced inward, first {string.Join("; ", wrong.Take(4))}");
    }

    private static bool IsFitting(byte slot) => slot is (byte)MeasuredBody.Slot.Bumper or (byte)MeasuredBody.Slot.Grille
                                                       or (byte)MeasuredBody.Slot.HeadLamp or (byte)MeasuredBody.Slot.TailLamp
                                                       or (byte)MeasuredBody.Slot.Indicator or (byte)MeasuredBody.Slot.Interior;

    // The generalised winding number of a closed mesh about p: the solid angles of its triangles over 4 pi.
    private static double Winding(List<(Vector3 A, Vector3 B, Vector3 C)> mesh, Vector3 p)
    {
        double sum = 0;
        foreach (var (ta, tb, tc) in mesh)
        {
            var a = ta - p; var b = tb - p; var c = tc - p;
            double la = a.Length(), lb = b.Length(), lc = c.Length();
            double det = Vector3.Dot(a, Vector3.Cross(b, c));
            double div = la * lb * lc + Vector3.Dot(a, b) * lc + Vector3.Dot(b, c) * la + Vector3.Dot(c, a) * lb;
            sum += 2 * Math.Atan2(det, div);
        }
        return sum / (4 * Math.PI);
    }

    [Theory, MemberData(nameof(Presets))]
    public void The_arches_stand_over_the_physics_wheels(string preset)
    {
        var (body, fit) = Build(preset);
        var m = body.Mesh;
        foreach (var axle in new[] { fit.Front, fit.Rear })
        {
            float tyre = axle.HubY;
            // No panel within the tyre's circle at its outer face.
            float outer = axle.Track / 2f + axle.TyreWidth / 2f;
            for (int i = 0; i < m.Vertices.Length; i++)
            {
                var v = m.Vertices[i];
                if (MathF.Abs(v.X) < outer - axle.TyreWidth) continue;
                float d = new Vector2(v.Z - axle.Z, v.Y - axle.HubY).Length();
                Assert.True(d > tyre, $"{preset}: a body point at {v} is inside the tyre on the axle at z {axle.Z}");
            }
            // And the arch closes over it: some point of the side stands just above the tyre's top.
            Assert.Contains(m.Vertices, v => MathF.Abs(v.Z - axle.Z) < 0.05f && v.Y > axle.HubY + tyre && v.Y < axle.HubY + tyre + 0.08f
                                             && MathF.Abs(v.X) > outer);
        }
    }

    [Fact]
    public void The_charger_is_orange_with_black_stripes_and_glass()
    {
        var (body, _) = Build("charger440");
        var slots = body.Mesh.TriangleSurface.Select(s => (MeasuredBody.Slot)s).ToHashSet();
        foreach (var slot in new[] { MeasuredBody.Slot.Panel, MeasuredBody.Slot.Door, MeasuredBody.Slot.Glass, MeasuredBody.Slot.Roof,
                                     MeasuredBody.Slot.Floor, MeasuredBody.Slot.Stripe, MeasuredBody.Slot.Bumper, MeasuredBody.Slot.TailLamp })
            Assert.Contains(slot, slots);
        Assert.Equal("orange", CoatOf(body, MeasuredBody.Slot.Door));
        Assert.Equal("orange", CoatOf(body, MeasuredBody.Slot.Panel));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Stripe));
        Assert.Equal("Glass", body.Materials[(int)MeasuredBody.Slot.Glass]);
    }

    [Theory]
    [InlineData("police_interceptor")]
    [InlineData("police_v8")]
    public void The_police_car_is_black_with_white_doors(string preset)
    {
        var (body, _) = Build(preset);
        Assert.Equal("white", CoatOf(body, MeasuredBody.Slot.Door));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Panel));
        Assert.Equal("gloss black", CoatOf(body, MeasuredBody.Slot.Roof));
        // Four doors: the door slot runs both sides of the B-pillar.
        var m = body.Mesh;
        var doorZ = Enumerable.Range(0, m.TriangleCount).Where(t => m.TriangleSurface[t] == (byte)MeasuredBody.Slot.Door)
                              .Select(t => m.Vertices[m.Indices[t * 3]].Z).ToList();
        Assert.True(doorZ.Max() - doorZ.Min() > 1.6f, $"doors span {doorZ.Max() - doorZ.Min():F2} m");
    }

    [Fact]
    public void A_preset_without_a_measured_body_keeps_its_shell()
    {
        Assert.False(MeasuredBody.Has("i4_economy"));
        Assert.Null(MeasuredBody.For("i4_economy", default, "Steel"));
    }

    [Fact]
    public void A_lofted_body_is_drawn_smooth_and_a_box_flat()
    {
        var (body, _) = Build("charger440");
        var parts = WorldPicture.Flat.Of(body.Mesh, body.Materials);
        // Along a smooth panel the corner normals differ from their triangle's face; on a box they never do.
        Assert.Contains(parts, p => Bent(p) > 0);
        var box = WorldPicture.Flat.Of(Figures.Box(Vector3.One), new[] { "Steel" });
        Assert.All(box, p => Assert.Equal(0, Bent(p)));

        static int Bent(WorldPicture.Flat p)
        {
            var pos = p.Positions; var n = p.Normals;
            int bent = 0;
            for (int i = 0; i < pos.Length; i += 3)
            {
                var face = Vector3.Normalize(Vector3.Cross(pos[i + 1] - pos[i], pos[i + 2] - pos[i]));
                for (int k = 0; k < 3; k++) if (Vector3.Dot(face, n[i + k]) < 0.9999f) bent++;
            }
            return bent;
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Its_lamps_bar_and_doors_are_on_its_own_shape(string preset)
    {
        var (body, fit) = Build(preset);
        var f = body.Fittings;
        var mesh = body.Mesh;
        // Every lamp's face is on an end, inside the body's width, and a head lamp and an indicator facing forward: an
        // American car signals behind with its tail lamps.
        Assert.NotEmpty(f.Lamps);
        foreach (var lamp in f.Lamps)
        {
            Assert.InRange(MathF.Abs(lamp.At.Z), fit.Length / 2f, fit.Length / 2f + 0.06f);
            Assert.InRange(MathF.Abs(lamp.At.X) + lamp.Width / 2f, 0f, fit.Width / 2f);
            // Not clipped away by the body's narrowing end.
            Assert.True(lamp.Width > 0.04f && lamp.Height > 0.03f, $"{lamp.Kind} {lamp.Width} x {lamp.Height}");
            Assert.Equal(lamp.Kind is CarFittings.LampKind.Head or CarFittings.LampKind.Indicator, lamp.At.Z > 0f);
        }
        Assert.Equal(2, f.Lamps.Count(l => l.Kind == CarFittings.LampKind.Head));
        Assert.Equal(2, f.Lamps.Count(l => l.Kind == CarFittings.LampKind.Reverse));
        Assert.Equal(2, f.Lamps.Count(l => l.Kind == CarFittings.LampKind.Indicator));
        // The bar stands on the roof: its underside within a centimetre or two of the crown.
        Assert.InRange(f.Roof.Base.Y, mesh.BoundsMax.Y - 0.03f, mesh.BoundsMax.Y + 0.001f);
        // Two doors a side on the saloon, one on the coupe, each from sill to belt or roof and hinged ahead of its rear.
        Assert.Equal(preset == "charger440" ? 2 : 4, f.Doors.Count);
        foreach (var d in f.Doors)
        {
            Assert.True(d.Width > 0.5f && d.Top > d.Bottom + 0.6f);
            Assert.InRange(MathF.Abs(d.HingeX), fit.Width / 2f - 0.05f, fit.Width / 2f);
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void No_lamp_box_stands_out_of_the_body(string preset)
    {
        // Every corner of a lamp box inside the body's ends is under the loft: straight down from above it, the loft
        // is met before the corner is.
        var (body, fit) = Build(preset);
        var m = body.Mesh;
        var tris = Enumerable.Range(0, m.TriangleCount)
                             .Select(t => (Slot: m.TriangleSurface[t], A: m.Vertices[m.Indices[t * 3]], B: m.Vertices[m.Indices[t * 3 + 1]], C: m.Vertices[m.Indices[t * 3 + 2]]))
                             .ToList();
        var loft = tris.Where(t => !IsFitting(t.Slot)).ToList();
        var corners = tris.Where(t => t.Slot is (byte)MeasuredBody.Slot.HeadLamp or (byte)MeasuredBody.Slot.TailLamp)
                          .SelectMany(t => new[] { t.A, t.B, t.C }).Where(v => MathF.Abs(v.Z) < fit.Length / 2f - 0.001f).Distinct().ToList();
        Assert.NotEmpty(corners);
        foreach (var v in corners)
        {
            float over = loft.Select(t => Over(t.A, t.B, t.C, v.X, v.Z)).Max();
            Assert.True(over > v.Y, $"{preset}: a lamp's corner at {v} stands over the body ({over:F3} m)");
        }

        // The height of triangle a, b, c over (x, z), or minus infinity where it is not over it.
        static float Over(Vector3 a, Vector3 b, Vector3 c, float x, float z)
        {
            float d = (b.Z - c.Z) * (a.X - c.X) + (c.X - b.X) * (a.Z - c.Z);
            if (MathF.Abs(d) < 1e-9f) return float.NegativeInfinity;
            float u = ((b.Z - c.Z) * (x - c.X) + (c.X - b.X) * (z - c.Z)) / d;
            float w = ((c.Z - a.Z) * (x - c.X) + (a.X - c.X) * (z - c.Z)) / d;
            return u < 0f || w < 0f || u + w > 1f ? float.NegativeInfinity : u * a.Y + w * b.Y + (1f - u - w) * c.Y;
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_outside_face_has_an_inside_but_the_glass(string preset)
    {
        // The body is a shell seen into through its glass: every face of the loft and its ends that is not glass has
        // the same triangle the other way round, in the interior's slot, so nothing beyond shows through it.
        var (body, _) = Build(preset);
        var m = body.Mesh;
        string Key(int t, bool reversed)
        {
            var v = new[] { m.Indices[t * 3], m.Indices[t * 3 + 1], m.Indices[t * 3 + 2] }.Select(i => m.Vertices[i]).ToArray();
            if (reversed) (v[1], v[2]) = (v[2], v[1]);
            // The same triangle from any of its corners.
            int first = Enumerable.Range(0, 3).OrderBy(k => (v[k].X, v[k].Y, v[k].Z)).First();
            return string.Join(";", Enumerable.Range(0, 3).Select(k => v[(first + k) % 3]));
        }
        var inside = Enumerable.Range(0, m.TriangleCount).Where(t => m.TriangleSurface[t] == (byte)MeasuredBody.Slot.Interior)
                               .Select(t => Key(t, reversed: true)).ToHashSet();
        var bare = Enumerable.Range(0, m.TriangleCount)
                             .Where(t => !IsFitting(m.TriangleSurface[t]) && m.TriangleSurface[t] != (byte)MeasuredBody.Slot.Glass
                                         && !inside.Contains(Key(t, reversed: false)))
                             .ToList();
        Assert.True(bare.Count == 0, $"{bare.Count} faces have no inside, the first in slot {(bare.Count > 0 ? (MeasuredBody.Slot)m.TriangleSurface[bare[0]] : default)}");
    }

    [Fact]
    public void The_coupes_head_lamps_show_only_while_lit()
    {
        var (body, _) = Build("charger440");
        Assert.All(body.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Head), l => Assert.True(l.Hidden));
        int Faces(bool lit)
        {
            var parts = new List<Part>();
            CarLights.Faces(body.Fittings, new CarLights.State(lit, false, false, null), 0, parts);
            return parts.Count;
        }
        Assert.Equal(Faces(true) - 2, Faces(false));
        // No lamp box is built where they hide: the grille is all that is there.
        Assert.DoesNotContain(body.Mesh.TriangleSurface, t => t == (byte)MeasuredBody.Slot.HeadLamp);
    }

    private static string CoatOf(MeasuredBody.Built body, MeasuredBody.Slot slot)
        => body.Coats.First(c => (c.Surfaces & (1u << (int)slot)) != 0).Paint.Name;
}
