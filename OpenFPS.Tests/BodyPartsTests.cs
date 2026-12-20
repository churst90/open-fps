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

    [Theory, MemberData(nameof(Presets))]
    public void Every_glass_opening_has_a_trim_surround_on_its_door_or_body(string preset)
    {
        var (body, fit) = Build(preset);
        var outline = MeasuredBody.Bodies[MeasuredBody.BodyOf(preset)];
        var side = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.WindowSurround && p.Side != 0).ToList();
        var expected = new List<(int Side, int Door)>();
        int nDoors = outline.Doors.Length;
        foreach (int sgn in new[] { -1, 1 })
            foreach (var w in outline.SideWindows)
            {
                float w0 = w.Min(p => p.X), w1 = w.Max(p => p.X);
                float best = 0f; int owner = -1;
                for (int d = 0; d < nDoors; d++)
                {
                    float d0 = outline.Doors[d].Min(p => p.X), d1 = outline.Doors[d].Max(p => p.X);
                    float overlap = MathF.Min(w1, d1) - MathF.Max(w0, d0);
                    if (overlap > best && overlap >= 0.5f * (w1 - w0)) { best = overlap; owner = (sgn < 0 ? 0 : nDoors) + d; }
                }
                expected.Add((sgn, owner));
            }
        Assert.Equal(expected.OrderBy(x => (x.Side, x.Door)), side.Select(p => (p.Side, p.Door)).OrderBy(x => x));
        var top = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.WindowSurround && p.Side == 0).ToList();
        int topExpected = 1 + (outline.BackWindow.Y - outline.BackWindow.X > 0.02f ? 1 : 0);
        Assert.Equal(topExpected, top.Count);
        Assert.All(top, p => Assert.Equal(-1, p.Door));
    }

    [Theory, MemberData(nameof(Presets))]
    public void Trim_follows_the_period_and_never_puts_chrome_on_1990s_bodies(string preset)
    {
        var (body, fit) = Build(preset);
        var outline = MeasuredBody.Bodies[MeasuredBody.BodyOf(preset)];
        var pieces = body.PartPieces;
        var trimKinds = new HashSet<BodyParts.Kind>
        {
            BodyParts.Kind.WindowSurround, BodyParts.Kind.DripRail, BodyParts.Kind.BeltMoulding,
            BodyParts.Kind.RockerMoulding, BodyParts.Kind.ArchLip,
        };
        var trim = pieces.Where(p => trimKinds.Contains(p.Kind)).ToList();
        Assert.Equal(2, trim.Count(p => p.Kind == BodyParts.Kind.BeltMoulding));
        if (outline.Year < 1980)
        {
            Assert.All(trim, p => Assert.Equal(MeasuredBody.Slot.Chrome, p.Slot));
            Assert.Equal(2, trim.Count(p => p.Kind == BodyParts.Kind.DripRail));
            Assert.Equal(2, trim.Count(p => p.Kind == BodyParts.Kind.RockerMoulding));
            Assert.Equal(4, trim.Count(p => p.Kind == BodyParts.Kind.ArchLip));
            foreach (var arch in trim.Where(p => p.Kind == BodyParts.Kind.ArchLip))
                foreach (var v in arch.Shape.Vertices)
                {
                    float rear = MathF.Sqrt((v.Y - fit.Rear.HubY) * (v.Y - fit.Rear.HubY) + (v.Z - fit.Rear.Z) * (v.Z - fit.Rear.Z));
                    float front = MathF.Sqrt((v.Y - fit.Front.HubY) * (v.Y - fit.Front.HubY) + (v.Z - fit.Front.Z) * (v.Z - fit.Front.Z));
                    Assert.True(MathF.Min(rear, front) >= MathF.Min(fit.Rear.HubY, fit.Front.HubY) - 0.005f,
                                $"{preset}: an arch lip reaches into a tyre");
                }
        }
        else
        {
            Assert.DoesNotContain(trim, p => p.Slot == MeasuredBody.Slot.Chrome);
            Assert.DoesNotContain(trim, p => p.Kind == BodyParts.Kind.DripRail);
            Assert.DoesNotContain(trim, p => p.Kind == BodyParts.Kind.RockerMoulding);
            Assert.DoesNotContain(trim, p => p.Kind == BodyParts.Kind.ArchLip);
            var rubberKinds = new HashSet<BodyParts.Kind> { BodyParts.Kind.WindowSurround, BodyParts.Kind.BeltMoulding };
            Assert.All(trim.Where(p => rubberKinds.Contains(p.Kind)), p => Assert.Equal(MeasuredBody.Slot.Rubber, p.Slot));
        }
    }

    [Fact]
    public void The_1980s_trim_is_black_with_drip_rails_and_the_1990s_can_be_given_chrome()
    {
        var outline = MeasuredBody.Bodies["sedan"];
        var vehicle = MachineRegistry.VehicleFor("charger440");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        var doors = MeasuredBody.FittingsOf(outline, fit).Doors;
        var eighties = BodyParts.Build(outline with { Year = 1985 }, fit, doors);
        var trimKinds = new HashSet<BodyParts.Kind> { BodyParts.Kind.WindowSurround, BodyParts.Kind.BeltMoulding, BodyParts.Kind.DripRail };
        Assert.All(eighties.Pieces.Where(p => trimKinds.Contains(p.Kind)), p => Assert.Equal(MeasuredBody.Slot.Trim, p.Slot));
        Assert.Equal(2, eighties.Pieces.Count(p => p.Kind == BodyParts.Kind.DripRail));
        Assert.DoesNotContain(eighties.Pieces, p => p.Kind == BodyParts.Kind.RockerMoulding || p.Kind == BodyParts.Kind.ArchLip);

        var chrome = BodyParts.Build(outline with { Year = 1995, Parts = new MeasuredBody.PartOverrides(Chrome: true) }, fit, doors);
        var belt = chrome.Pieces.Where(p => p.Kind == BodyParts.Kind.WindowSurround && p.Side != 0 || p.Kind == BodyParts.Kind.BeltMoulding);
        Assert.All(belt, p => Assert.Equal(MeasuredBody.Slot.Chrome, p.Slot));
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_body_has_a_front_and_rear_plate_of_the_us_size_in_a_recessed_frame(string preset)
    {
        var (body, fit) = Build(preset);
        var plates = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.Plate).ToList();
        Assert.Equal(2, plates.Count);
        Assert.All(plates, p => Assert.Equal(MeasuredBody.Slot.Plate, p.Slot));
        var front = plates.Single(p => p.Shape.Vertices.Average(v => v.Z) > 0f);
        var rear = plates.Single(p => p.Shape.Vertices.Average(v => v.Z) < 0f);
        foreach (var p in plates)
        {
            float w = p.Shape.Vertices.Max(v => v.X) - p.Shape.Vertices.Min(v => v.X);
            float h = p.Shape.Vertices.Max(v => v.Y) - p.Shape.Vertices.Min(v => v.Y);
            Assert.InRange(w, 0.3048f - 0.002f, 0.3048f + 0.002f);
            Assert.InRange(h, 0.1524f - 0.002f, 0.1524f + 0.002f);
            Assert.InRange((p.Shape.Vertices.Max(v => v.X) + p.Shape.Vertices.Min(v => v.X)) / 2f, -0.002f, 0.002f);
        }
        Assert.True(front.Shape.Vertices.Min(v => v.Z) >= fit.Length / 2f);
        Assert.True(rear.Shape.Vertices.Max(v => v.Z) <= -fit.Length / 2f);
        var frames = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.PlateFrame).ToList();
        Assert.Equal(2, frames.Count);
        Assert.All(frames, fr => Assert.Equal(MeasuredBody.Slot.Trim, fr.Slot));
        foreach (var plate in plates)
        {
            bool isFront = ReferenceEquals(plate, front);
            var frame = frames.Single(fr => (fr.Shape.Vertices.Average(v => v.Z) > 0f) == isFront);
            float rimReach = isFront
                ? frame.Shape.Vertices.Max(v => v.Z) - plate.Shape.Vertices.Max(v => v.Z)
                : plate.Shape.Vertices.Min(v => v.Z) - frame.Shape.Vertices.Min(v => v.Z);
            Assert.True(rimReach > 0.004f, $"{preset}: plate does not sit in its frame");
        }
        var lenses = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.PlateLampLens).ToList();
        Assert.Single(lenses);
        Assert.Equal(MeasuredBody.Slot.Plate, lenses[0].Slot);
        Assert.True(lenses[0].Shape.Vertices.Max(v => v.Z) < 0f);
    }

    [Theory, MemberData(nameof(Presets))]
    public void The_rear_plate_has_a_small_lamp_above_it(string preset)
    {
        var (body, fit) = Build(preset);
        var rearPlate = body.PartPieces.Single(p => p.Kind == BodyParts.Kind.Plate && p.Shape.Vertices.Average(v => v.Z) < 0f);
        var lamp = body.PartPieces.Single(p => p.Kind == BodyParts.Kind.PlateLamp);
        Assert.Equal(MeasuredBody.Slot.Trim, lamp.Slot);
        Assert.True(lamp.Shape.Vertices.Min(v => v.Y) > rearPlate.Shape.Vertices.Max(v => v.Y),
                    $"{preset}: the plate lamp is not above the rear plate");
        Assert.True(lamp.Shape.Vertices.Max(v => v.Z) < -fit.Length / 2f);
        float width = lamp.Shape.Vertices.Max(v => v.X) - lamp.Shape.Vertices.Min(v => v.X);
        float height = lamp.Shape.Vertices.Max(v => v.Y) - lamp.Shape.Vertices.Min(v => v.Y);
        Assert.InRange(width, 0.05f, 0.12f);
        Assert.InRange(height, 0.015f, 0.045f);
    }

    private static string CoatOf(MeasuredBody.Built body, MeasuredBody.Slot slot)
        => body.Coats.First(c => (c.Surfaces & (1u << (int)slot)) != 0).Paint.Name;
}
