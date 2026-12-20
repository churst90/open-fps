using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The small parts of the built bodies (docs/VEHICLE_FLEET.md step 1): mirrors, handles, trim, plates, wipers and an
/// aerial, by era, built on anchors the outline gives.
/// </summary>
public class BodyPartsTests
{
    public static TheoryData<string> Presets => new(MeasuredBody.Presets.Where(p => !MeasuredBody.IsImported(p)));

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
    public void Every_livery_coats_the_new_slots_and_they_have_their_paints(string preset)
    {
        var (body, _) = Build(preset);
        foreach (var slot in new[] { MeasuredBody.Slot.Chrome, MeasuredBody.Slot.Rubber, MeasuredBody.Slot.MirrorGlass,
                                     MeasuredBody.Slot.Plate, MeasuredBody.Slot.Trim })
            Assert.Contains(body.Coats, c => (c.Surfaces & (1u << (int)slot)) != 0);
        Assert.Equal("chrome", CoatOf(body, MeasuredBody.Slot.Chrome));
        Assert.Equal("rubber", CoatOf(body, MeasuredBody.Slot.Rubber));
        Assert.Equal("mirror glass", CoatOf(body, MeasuredBody.Slot.MirrorGlass));
        Assert.Equal("plate", CoatOf(body, MeasuredBody.Slot.Plate));
        Assert.Equal("trim black", CoatOf(body, MeasuredBody.Slot.Trim));
        var trim = body.Coats.First(c => c.Paint.Name == "trim black").Paint;
        var plastic = body.Coats.First(c => c.Paint.Name == "black plastic").Paint;
        Assert.True(trim.Roughness > plastic.Roughness, "trim black is rougher than black plastic");
        var glass = body.Coats.First(c => c.Paint.Name == "mirror glass").Paint;
        Assert.Equal(1f, glass.Metallic);
        Assert.InRange(glass.Roughness, 0f, 0.05f);
        var plate = body.Coats.First(c => c.Paint.Name == "plate").Paint;
        Assert.True(plate.Color.X > 0.5f && plate.Color.Y > 0.5f && plate.Color.Z > 0.5f);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_built_body_has_its_period_mirrors_facing_back(string preset)
    {
        var (body, fit) = Build(preset);
        var outline = MeasuredBody.Bodies[MeasuredBody.BodyOf(preset)];
        bool one = outline.Year < 1968 && !(outline.Parts?.BothMirrors ?? false);
        var glass = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.MirrorGlass).ToList();
        var housing = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.MirrorHousing).ToList();
        Assert.Equal(one ? 1 : 2, glass.Count);
        Assert.Equal(one ? 1 : 2, housing.Count);
        Assert.Equal(one ? new[] { -1 } : new[] { -1, 1 }, glass.Select(g => g.Side).OrderBy(x => x).ToArray());
        Assert.Equal(glass.Select(g => g.Side), housing.Select(g => g.Side));
        foreach (var g in glass)
        {
            Assert.Equal(MeasuredBody.Slot.MirrorGlass, g.Slot);
            foreach (int t in Enumerable.Range(0, g.Shape.TriangleCount))
            {
                var a = g.Shape.Vertices[g.Shape.Indices[t * 3]];
                var b = g.Shape.Vertices[g.Shape.Indices[t * 3 + 1]];
                var c = g.Shape.Vertices[g.Shape.Indices[t * 3 + 2]];
                var n = Vector3.Normalize(Vector3.Cross(b - a, c - a));
                Assert.True(n.Z < -0.98f, $"{preset}: mirror glass faces {n}");
            }
        }
        // Mirrors stand outside the body's width, and the body mesh measured by the size tests carries none.
        Assert.DoesNotContain(body.Mesh.TriangleSurface, s => s == (byte)MeasuredBody.Slot.MirrorGlass);
        Assert.True(glass.SelectMany(g => g.Shape.Vertices).Max(v => MathF.Abs(v.X)) > fit.Width / 2f + 0.02f,
                    $"{preset}: no mirror stands outside the body's {fit.Width:F2} m width");
    }

    [Fact]
    public void The_1960s_rule_gives_one_driver_side_mirror_before_1968()
    {
        var outline = MeasuredBody.Bodies["coupe1969"];
        var vehicle = MachineRegistry.VehicleFor("charger440");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        var doors = MeasuredBody.FittingsOf(outline, fit).Doors;
        var early = BodyParts.Build(outline with { Year = 1967 }, fit, doors);
        var one = Assert.Single(early.Pieces, p => p.Kind == BodyParts.Kind.MirrorGlass);
        Assert.Equal(-1, one.Side);
        var later = BodyParts.Build(outline with { Year = 1968 }, fit, doors);
        Assert.Equal(2, later.Pieces.Count(p => p.Kind == BodyParts.Kind.MirrorGlass));
    }

    [Theory]
    [InlineData("charger440", 0.1295f, 0.0748f)]
    [InlineData("police_interceptor", 0.172f, 0.101f)]
    [InlineData("powerstroke73", 0.187f, 0.125f)]
    [InlineData("mail_truck", 0.184f, 0.116f)]
    public void Mirror_glass_matches_its_periods_measured_figures(string preset, float width, float height)
    {
        var (body, _) = Build(preset);
        var glass = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.MirrorGlass).ToList();
        Assert.NotEmpty(glass);
        float toe = 5f * MathF.PI / 180f;
        foreach (var g in glass)
        {
            float w = g.Side > 0 ? MathF.Cos(toe) : MathF.Cos(toe);
            var widthAxis = Vector3.Normalize(new Vector3(w, 0f, g.Side * MathF.Sin(toe)));
            float spanW = g.Shape.Vertices.Max(v => Vector3.Dot(v, widthAxis)) - g.Shape.Vertices.Min(v => Vector3.Dot(v, widthAxis));
            float spanH = g.Shape.Vertices.Max(v => v.Y) - g.Shape.Vertices.Min(v => v.Y);
            Assert.InRange(spanW, width - 0.006f, width + 0.006f);
            Assert.InRange(spanH, height - 0.006f, height + 0.006f);
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Mirror_housings_are_rounded_shells_not_boxes(string preset)
    {
        var (body, _) = Build(preset);
        foreach (var h in body.PartPieces.Where(p => p.Kind == BodyParts.Kind.MirrorHousing))
        {
            // A rounded shell has more than six face directions; a box would have six.
            var dirs = Enumerable.Range(0, h.Shape.TriangleCount).Select(t =>
            {
                var a = h.Shape.Vertices[h.Shape.Indices[t * 3]];
                var b = h.Shape.Vertices[h.Shape.Indices[t * 3 + 1]];
                var c = h.Shape.Vertices[h.Shape.Indices[t * 3 + 2]];
                return Vector3.Normalize(Vector3.Cross(b - a, c - a));
            }).ToList();
            Assert.True(dirs.Count > 100, $"{preset}: a mirror housing is {dirs.Count} triangles, too flat to be rounded");
            Assert.True(dirs.Select(d => (MathF.Round(d.X, 1), MathF.Round(d.Y, 1), MathF.Round(d.Z, 1))).Distinct().Count() > 12);
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_door_has_a_handle_and_the_front_doors_a_chrome_lock(string preset)
    {
        var (body, fit) = Build(preset);
        var outline = MeasuredBody.Bodies[MeasuredBody.BodyOf(preset)];
        int n = outline.Doors.Length;
        var handles = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.Handle).ToList();
        Assert.Equal(2 * n, handles.Count);
        foreach (int side in new[] { -1, 1 })
            Assert.Equal(n, handles.Count(h => h.Side == side));
        Assert.Equal(Enumerable.Range(0, 2 * n).OrderBy(i => i), handles.Select(h => h.Door).OrderBy(i => i));
        var locks = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.Lock).ToList();
        Assert.Equal(2 * Math.Sign(n), locks.Count);
        Assert.All(locks, l => Assert.Equal(MeasuredBody.Slot.Chrome, l.Slot));
        foreach (var l in locks)
        {
            float span = l.Shape.Vertices.Max(v => v.Y) - l.Shape.Vertices.Min(v => v.Y);
            Assert.InRange(span, 0.012f, 0.022f);
        }
        bool recessed = outline.Year >= 1980;
        var recesses = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.HandleRecess).ToList();
        Assert.Equal(recessed ? 2 * n : 0, recesses.Count);
        if (recessed)
        {
            Assert.All(recesses, r => Assert.Equal(MeasuredBody.Slot.Trim, r.Slot));
            Assert.All(recesses, r => Assert.True(r.Shape.TriangleCount >= 16, "a finger pocket must be real geometry"));
        }
        // Handles follow the era's finish: chrome on the 1969 coupe, black where the body says so, body colour otherwise.
        var expected = outline.Parts?.HandleFinish == "black" ? MeasuredBody.Slot.Trim
            : outline.Year < 1980 ? MeasuredBody.Slot.Chrome : MeasuredBody.Slot.Door;
        Assert.All(handles, h => Assert.Equal(expected, h.Slot));
    }

    private static string CoatOf(MeasuredBody.Built body, MeasuredBody.Slot slot)
        => body.Coats.First(c => (c.Surfaces & (1u << (int)slot)) != 0).Paint.Name;
}
