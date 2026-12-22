using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using Xunit;
using Xunit.Abstractions;

namespace OpenFPS.Tests;

/// <summary>
/// The small parts of the built bodies (docs/VEHICLE_FLEET.md step 1): mirrors, handles, trim, plates, wipers and an
/// aerial, by era, built on anchors the outline gives.
/// </summary>
public class BodyPartsTests
{
    private readonly ITestOutputHelper _out;
    public BodyPartsTests(ITestOutputHelper output) => _out = output;

    public static TheoryData<string, string> Presets
    {
        get
        {
            var data = new TheoryData<string, string>();
            foreach (string preset in MeasuredBody.Presets)
                foreach (string body in MeasuredBody.BodiesOf(preset))
                    if (!MeasuredBody.IsImported(preset, body)) data.Add(preset, body);
            // The minivan is listed on no preset (its height has no fit); v6 previews its parts.
            data.Add("v6", "minivan1995");
            return data;
        }
    }

    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit) Build(string preset, string body)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle));
        Assert.NotNull(fit);
        var built = MeasuredBody.For(preset, body, fit.Value, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        Assert.NotNull(built);
        return (built, fit.Value);
    }

    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit) Build(string preset)
        => Build(preset, MeasuredBody.BodyOf(preset));

    [Theory, MemberData(nameof(Presets))]
    public void Every_livery_coats_the_new_slots_and_they_have_their_paints(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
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
    public void Every_built_body_has_its_period_mirrors_facing_back(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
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
            var widthAxis = Vector3.Normalize(new Vector3(MathF.Cos(toe), 0f, g.Side * MathF.Sin(toe)));
            float spanW = g.Shape.Vertices.Max(v => Vector3.Dot(v, widthAxis)) - g.Shape.Vertices.Min(v => Vector3.Dot(v, widthAxis));
            float spanH = g.Shape.Vertices.Max(v => v.Y) - g.Shape.Vertices.Min(v => v.Y);
            Assert.InRange(spanW, width - 0.006f, width + 0.006f);
            Assert.InRange(spanH, height - 0.006f, height + 0.006f);
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Mirror_housings_are_rounded_shells_not_boxes(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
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
    public void Every_door_has_a_handle_and_the_front_doors_a_chrome_lock(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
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
    public void Every_glass_opening_has_a_trim_surround_on_its_door_or_body(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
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
    public void Trim_follows_the_make_within_its_era(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        var make = MeasuredBody.Makes[body.Make];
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
            return;
        }
        var makeKinds = new HashSet<BodyParts.Kind>
        {
            BodyParts.Kind.WindowSurround, BodyParts.Kind.DripRail, BodyParts.Kind.BeltMoulding,
        };
        var expected = make.Trim(outline.Year) == "chrome" ? MeasuredBody.Slot.Chrome : MeasuredBody.Slot.Trim;
        Assert.All(trim.Where(p => makeKinds.Contains(p.Kind)), p => Assert.Equal(expected, p.Slot));
        Assert.Equal(4, trim.Count(p => p.Kind == BodyParts.Kind.ArchLip));
        Assert.All(trim.Where(p => p.Kind == BodyParts.Kind.ArchLip), p => Assert.Equal(MeasuredBody.Slot.Trim, p.Slot));
        if (outline.Year < 1990)
        {
            Assert.Equal(2, trim.Count(p => p.Kind == BodyParts.Kind.DripRail));
            Assert.DoesNotContain(trim, p => p.Kind == BodyParts.Kind.RockerMoulding);
        }
        else
        {
            Assert.DoesNotContain(trim, p => p.Kind == BodyParts.Kind.DripRail);
            Assert.DoesNotContain(trim, p => p.Kind == BodyParts.Kind.RockerMoulding);
            if (!make.Ornament) Assert.NotEqual(MeasuredBody.Slot.Chrome, expected);
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_makes_trim_habits_reach_its_trim_bumpers_and_luxury_ornament(string preset, string choice)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        string panelMaterial = MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel);
        var baseOutline = MeasuredBody.Bodies[choice];
        var candidates = MeasuredBody.Makes.Values
            .Where(m => m.Builds(baseOutline.Class) && m.Sells(baseOutline.Year)).ToList();
        foreach (var make in candidates)
        {
            var body = MeasuredBody.For(preset, choice, fit, panelMaterial, make.Name)!;
            var outline = baseOutline;
            if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
            float across = fit.Width / outline.Width;
            var trimKinds = new HashSet<BodyParts.Kind>
            {
                BodyParts.Kind.WindowSurround, BodyParts.Kind.DripRail, BodyParts.Kind.BeltMoulding,
            };
            var expectedTrim = make.Trim(outline.Year) == "chrome" ? MeasuredBody.Slot.Chrome : MeasuredBody.Slot.Trim;
            Assert.All(body.PartPieces.Where(p => trimKinds.Contains(p.Kind)), p => Assert.Equal(expectedTrim, p.Slot));
            if (outline.Fittings.Any(f => f.Slot == MeasuredBody.Slot.Grille && f.End == "front"))
            {
                var surround = Assert.Single(body.PartPieces, p => p.Kind == BodyParts.Kind.GrilleSurround);
                var surroundSlot = make.Surround switch
                {
                    "chrome" => MeasuredBody.Slot.Chrome, "black" => MeasuredBody.Slot.Trim, _ => MeasuredBody.Slot.Panel,
                };
                Assert.Equal(surroundSlot, surround.Slot);
            }
            bool hasBumper = outline.Fittings.Any(f => f.Slot == MeasuredBody.Slot.Bumper);
            bool bodyPaints = outline.Painted?.Contains(MeasuredBody.Slot.Bumper) ?? false;
            uint bumperBit = 1u << (int)MeasuredBody.Slot.Bumper;
            if (hasBumper)
            {
                if (bodyPaints)
                {
                    Assert.NotEqual(0u, body.PopularSlots & bumperBit);
                    Assert.DoesNotContain(body.Coats, c => (c.Surfaces & bumperBit) != 0);
                }
                else
                {
                    string finish = make.Bumper(outline.Year);
                    if (finish == "body")
                    {
                        Assert.NotEqual(0u, body.PopularSlots & bumperBit);
                        Assert.DoesNotContain(body.Coats, c => (c.Surfaces & bumperBit) != 0);
                    }
                    else
                    {
                        Assert.Equal(finish == "chrome" ? "chrome" : "black plastic", CoatOf(body, MeasuredBody.Slot.Bumper));
                        Assert.Equal(0u, body.PopularSlots & bumperBit);
                    }
                }
            }
            if (outline.Year >= 1990 && !make.Ornament)
            {
                Assert.NotEqual(MeasuredBody.Slot.Chrome, expectedTrim);
                if (hasBumper && !bodyPaints) Assert.NotEqual("chrome", make.Bumper(outline.Year));
            }
            var ornaments = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.BonnetOrnament).ToList();
            if (make.Ornament)
            {
                Assert.Equal("chrome", make.Trim(1985));
                Assert.Equal("chrome", make.Trim(1995));
                Assert.Equal(MeasuredBody.Slot.Chrome, expectedTrim);
                if (hasBumper && !bodyPaints) Assert.Equal("chrome", CoatOf(body, MeasuredBody.Slot.Bumper));
                var ornament = Assert.Single(ornaments);
                Assert.Equal(MeasuredBody.Slot.Chrome, ornament.Slot);
                Assert.Equal(-1, ornament.Door);
                Assert.Equal(0, ornament.Side);
                float low = float.MaxValue, high = 0f;
                for (int t = 0; t < ornament.Shape.TriangleCount; t++)
                {
                    var a = ornament.Shape.Vertices[ornament.Shape.Indices[t * 3]];
                    var b = ornament.Shape.Vertices[ornament.Shape.Indices[t * 3 + 1]];
                    var c = ornament.Shape.Vertices[ornament.Shape.Indices[t * 3 + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    Assert.True(n.Length() > 1e-8f);
                    Assert.True(Vector3.Dot(Vector3.Normalize(n), ornament.Outward[t]) > 0f);
                }
                foreach (var v in ornament.Shape.Vertices)
                {
                    var (dist, _) = ToBodySurface(outline, fit, across, v);
                    Assert.True(dist >= -0.0005f, $"{preset}/{choice}/{make.Name}: ornament sinks {dist:F4} m into the body");
                    Assert.True(dist <= 0.12f, $"{preset}/{choice}/{make.Name}: ornament floats {dist:F3} m off the body");
                    low = MathF.Min(low, dist);
                    high = MathF.Max(high, dist);
                }
                Assert.True(low <= 0.010f, $"{preset}/{choice}/{make.Name}: ornament base does not meet the bonnet ({low:F3} m)");
                Assert.True(high >= 0.05f, $"{preset}/{choice}/{make.Name}: ornament does not stand up ({high:F3} m)");
            }
            else
                Assert.Empty(ornaments);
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
        Assert.DoesNotContain(eighties.Pieces, p => p.Kind == BodyParts.Kind.RockerMoulding);
        Assert.Equal(4, eighties.Pieces.Count(p => p.Kind == BodyParts.Kind.ArchLip));

        var chrome = BodyParts.Build(outline with { Year = 1995, Parts = new MeasuredBody.PartOverrides(Chrome: true) }, fit, doors);
        var belt = chrome.Pieces.Where(p => p.Kind == BodyParts.Kind.WindowSurround && p.Side != 0 || p.Kind == BodyParts.Kind.BeltMoulding);
        Assert.All(belt, p => Assert.Equal(MeasuredBody.Slot.Chrome, p.Slot));
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_body_has_a_front_and_rear_plate_of_the_us_size_in_a_recessed_frame(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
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
    public void The_rear_plate_has_a_small_lamp_above_it(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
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

    [Theory, MemberData(nameof(Presets))]
    public void Two_black_wipers_park_along_the_windscreen_foot(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        var wipers = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.Wiper).ToList();
        Assert.Equal(2, wipers.Count);
        Assert.Equal(new[] { -1, 1 }, wipers.Select(w => w.Side).OrderBy(x => x).ToArray());
        float footZ = MeasuredBody.ZOf(outline, fit, outline.Windscreen.Y);
        foreach (var w in wipers)
        {
            Assert.Equal(MeasuredBody.Slot.Trim, w.Slot);
            Assert.Equal(-1, w.Door);
            float avgZ = w.Shape.Vertices.Average(v => v.Z);
            Assert.InRange(avgZ, footZ - 0.08f, footZ + 0.02f);
            float spanX = w.Shape.Vertices.Max(v => v.X) - w.Shape.Vertices.Min(v => v.X);
            Assert.InRange(spanX, 0.28f, 0.85f);
            float spanZ = w.Shape.Vertices.Max(v => v.Z) - w.Shape.Vertices.Min(v => v.Z);
            Assert.True(spanZ < 0.12f, $"{preset}: a wiper does not lie along the windscreen foot");
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void An_aerial_stands_on_the_front_right_wing_only_where_the_period_allows(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        bool expected = outline.Parts?.Aerial ?? outline.Year < 1990;
        var aerials = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.Aerial).ToList();
        Assert.Equal(expected ? 1 : 0, aerials.Count);
        if (!expected) return;
        var aerial = aerials[0];
        Assert.Equal(MeasuredBody.Slot.Chrome, aerial.Slot);
        Assert.Equal(1, aerial.Side);
        Assert.Equal(-1, aerial.Door);
        float height = aerial.Shape.Vertices.Max(v => v.Y) - aerial.Shape.Vertices.Min(v => v.Y);
        Assert.InRange(height, 0.70f, 1.05f);
        float spanX = aerial.Shape.Vertices.Max(v => v.X) - aerial.Shape.Vertices.Min(v => v.X);
        Assert.True(spanX < 0.06f, $"{preset}: the aerial mast is not thin");
    }

    [Fact]
    public void Aerial_overrides_work_both_ways()
    {
        var outline = MeasuredBody.Bodies["sedan"];
        var vehicle = MachineRegistry.VehicleFor("charger440");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        var doors = MeasuredBody.FittingsOf(outline, fit).Doors;
        Assert.DoesNotContain(BodyParts.Build(outline, fit, doors).Pieces, p => p.Kind == BodyParts.Kind.Aerial);
        Assert.Single(BodyParts.Build(outline with { Parts = new MeasuredBody.PartOverrides(Aerial: true) }, fit, doors).Pieces,
                      p => p.Kind == BodyParts.Kind.Aerial);
        var coupe = MeasuredBody.Bodies["coupe1969"];
        Assert.Single(BodyParts.Build(coupe, fit, doors).Pieces, p => p.Kind == BodyParts.Kind.Aerial);
        Assert.DoesNotContain(BodyParts.Build(coupe with { Parts = new MeasuredBody.PartOverrides(Aerial: false) }, fit, doors).Pieces,
                              p => p.Kind == BodyParts.Kind.Aerial);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_arch_has_a_narrow_lip_a_few_millimetres_proud(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        float across = fit.Width / outline.Width;
        var lips = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.ArchLip).ToList();
        Assert.Equal(4, lips.Count);
        Assert.Equal(2, lips.Count(p => p.Side > 0));
        Assert.Equal(2, lips.Count(p => p.Side < 0));
        string? finish = outline.Parts?.TrimFinish?.ToLowerInvariant();
        if (outline.Parts?.Chrome == true) finish = "chrome";
        bool chrome = finish == "chrome" || (finish != "black" && finish != "rubber" && outline.Year < 1980);
        MeasuredBody.Slot expected = finish == "rubber" ? MeasuredBody.Slot.Rubber : chrome ? MeasuredBody.Slot.Chrome : MeasuredBody.Slot.Trim;
        foreach (var lip in lips)
        {
            Assert.Equal(expected, lip.Slot);
            Assert.InRange(lip.Width, 0.010f, 0.020f);
            float proud = 0f, low = 0f;
            foreach (var v in lip.Shape.Vertices)
            {
                float rear = MathF.Sqrt((v.Y - fit.Rear.HubY) * (v.Y - fit.Rear.HubY) + (v.Z - fit.Rear.Z) * (v.Z - fit.Rear.Z));
                float front = MathF.Sqrt((v.Y - fit.Front.HubY) * (v.Y - fit.Front.HubY) + (v.Z - fit.Front.Z) * (v.Z - fit.Front.Z));
                float r = MathF.Min(rear, front);
                var axle = rear < front ? fit.Rear : fit.Front;
                float radius = axle.HubY + outline.Arch;
                Assert.True(r >= MathF.Min(fit.Rear.HubY, fit.Front.HubY) - 0.005f,
                            $"{preset}/{choice}: an arch lip reaches into a tyre");
                Assert.InRange(r, radius - 0.03f, radius + 0.03f);
                var (dist, inside) = ToBodySurface(outline, fit, across, v);
                Assert.True(dist >= -0.001f && dist <= 0.012f,
                            $"{preset}/{choice}: arch lip vertex {v} is {dist * 1000f:F1} mm from the body (inside {inside})");
                proud = MathF.Max(proud, dist);
                low = MathF.Min(low, dist);
            }
            Assert.True(proud >= 0.005f, $"{preset}/{choice}: an arch lip stands only {proud * 1000f:F1} mm proud of the body");
            Assert.InRange(low, -0.001f, 0.004f);
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_1990s_body_has_a_black_frit_band_on_its_glass_edges(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        var frits = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.FritBand).ToList();
        if (outline.Year < 1990)
        {
            Assert.Empty(frits);
            return;
        }
        bool back = outline.BackWindow.Y - outline.BackWindow.X > 0.02f;
        Assert.Equal(back ? 2 : 1, frits.Count);
        Assert.Equal("trim black", CoatOf(body, MeasuredBody.Slot.Trim));
        var ranges = back ? new[] { outline.Windscreen, outline.BackWindow } : new[] { outline.Windscreen };
        for (int i = 0; i < frits.Count; i++)
        {
            var frit = frits[i];
            var range = ranges[i];
            Assert.Equal(MeasuredBody.Slot.Trim, frit.Slot);
            Assert.Equal(0, frit.Side);
            Assert.Equal(-1, frit.Door);
            Assert.InRange(frit.Width, 0.040f, 0.080f);
            foreach (var v in frit.Shape.Vertices)
            {
                float s = BodyParts.SOfZ(outline, fit, v.Z);
                Assert.InRange(s, range.X - 0.003f, range.Y + 0.003f);
            }
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_makes_grille_sits_inside_its_opening_and_outside_the_body(string preset, string choice)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        string panelMaterial = MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel);
        var baseOutline = MeasuredBody.Bodies[choice];
        var candidates = MeasuredBody.Makes.Values
            .Where(m => m.Builds(baseOutline.Class) && m.Sells(baseOutline.Year)).ToList();
        Assert.NotEmpty(candidates);
        foreach (var make in candidates)
        {
            var body = MeasuredBody.For(preset, choice, fit, panelMaterial, make.Name)!;
            Assert.Equal(make.Name, body.Make);
            var outline = baseOutline;
            if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
            var grille = outline.Fittings.FirstOrDefault(f => f.Slot == MeasuredBody.Slot.Grille && f.End == "front");
            var bars = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.GrilleBar).ToList();
            var surrounds = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.GrilleSurround).ToList();
            var slots = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.GrillePanel).ToList();
            if (grille == null)
            {
                Assert.Empty(bars);
                Assert.Empty(surrounds);
                Assert.Empty(slots);
                continue;
            }
            Assert.Single(surrounds);
            var surroundSlot = make.Surround switch
            {
                "chrome" => MeasuredBody.Slot.Chrome, "black" => MeasuredBody.Slot.Trim, _ => MeasuredBody.Slot.Panel,
            };
            Assert.Equal(surroundSlot, surrounds[0].Slot);
            int expected = make.Grille switch
            {
                MeasuredBody.GrillePattern.Horizontal or MeasuredBody.GrillePattern.Vertical
                    or MeasuredBody.GrillePattern.Slot => make.GrilleBars,
                MeasuredBody.GrillePattern.EggCrate or MeasuredBody.GrillePattern.FineMesh => 2 * make.GrilleBars,
                MeasuredBody.GrillePattern.Split => make.GrilleBars + 1,
                _ => 0,
            };
            Assert.Equal(expected, bars.Count);
            Assert.Equal(make.Grille == MeasuredBody.GrillePattern.Slot ? 1 : 0, slots.Count);
            if (slots.Count == 1) Assert.Equal(MeasuredBody.Slot.Panel, slots[0].Slot);
            float across = fit.Width / outline.Width, half = fit.Length / 2f;
            float x0 = grille.X.X * across, x1 = grille.X.Y * across, y0 = grille.Y.X, y1 = grille.Y.Y;
            foreach (var piece in bars.Concat(surrounds).Concat(slots))
            {
                Assert.Equal(-1, piece.Door);
                Assert.Equal(0, piece.Side);
                foreach (var v in piece.Shape.Vertices)
                {
                    Assert.InRange(v.X, x0 - 1e-4f, x1 + 1e-4f);
                    Assert.InRange(v.Y, y0 - 1e-4f, y1 + 1e-4f);
                    Assert.True(v.Z > half, $"{preset}/{choice}/{make.Name}: grille vertex {v} is inside the body");
                    var (dist, inside) = ToBodySurface(outline, fit, across, v);
                    Assert.False(inside && dist < -0.0005f, $"{preset}/{choice}/{make.Name}: grille sinks into the body");
                }
            }
            Assert.Contains(body.Mesh.TriangleSurface, s => s == (byte)MeasuredBody.Slot.Grille);
        }
    }

    [Fact]
    public void All_six_grille_patterns_are_built_and_placed_on_a_saloon()
    {
        var vehicle = MachineRegistry.VehicleFor("v6");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        var outline = MeasuredBody.Bodies["saloon1984"];
        var seen = new HashSet<MeasuredBody.GrillePattern>();
        string panel = MachineRegistry.Shell("v6").MaterialOf(BodyFace.Panel);
        foreach (var make in MeasuredBody.Makes.Values.Where(m => m.Builds(outline.Class) && m.Sells(outline.Year)))
        {
            var body = MeasuredBody.For("v6", "saloon1984", fit, panel, make.Name)!;
            Assert.Contains(body.PartPieces, p => p.Kind == BodyParts.Kind.GrilleSurround);
            Assert.Contains(body.PartPieces, p => p.Kind == BodyParts.Kind.GrilleBar);
            seen.Add(make.Grille);
        }
        Assert.Equal(Enum.GetValues<MeasuredBody.GrillePattern>().Order(), seen.Order());
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_make_wears_its_badges_and_wordmark_at_the_ends_and_outside_the_body(string preset, string choice)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        string panelMaterial = MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel);
        var baseOutline = MeasuredBody.Bodies[choice];
        var candidates = MeasuredBody.Makes.Values
            .Where(m => m.Builds(baseOutline.Class) && m.Sells(baseOutline.Year)).ToList();
        foreach (var make in candidates)
        {
            var body = MeasuredBody.For(preset, choice, fit, panelMaterial, make.Name)!;
            var outline = baseOutline;
            if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
            float across = fit.Width / outline.Width, half = fit.Length / 2f;
            var bases = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.BadgeBase).ToList();
            var enamels = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.BadgeEnamel).ToList();
            var words = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.Wordmark).ToList();
            var wingBases = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.WingBadgeBase).ToList();
            var wingEnamels = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.WingBadgeEnamel).ToList();
            Assert.Equal(2, bases.Count);
            Assert.Equal(2, enamels.Count);
            Assert.Single(words);
            Assert.All(bases, p => Assert.Equal(MeasuredBody.Slot.Chrome, p.Slot));
            Assert.All(enamels, p => Assert.Equal(MeasuredBody.Slot.Badge, p.Slot));
            Assert.All(words, p => Assert.Equal(MeasuredBody.Slot.Chrome, p.Slot));
            Assert.All(bases.Concat(enamels), p => { Assert.Equal(-1, p.Door); Assert.Equal(0, p.Side); });
            int wingExpected = outline.Year < 1980 ? 2 : 0;
            Assert.Equal(wingExpected, wingBases.Count);
            Assert.Equal(wingExpected, wingEnamels.Count);
            if (wingExpected > 0)
            {
                Assert.All(wingBases, p => Assert.Equal(MeasuredBody.Slot.Chrome, p.Slot));
                Assert.All(wingEnamels, p => Assert.Equal(MeasuredBody.Slot.Badge, p.Slot));
                Assert.Equal(new[] { -1, 1 }, wingBases.Select(p => p.Side).Order());
                Assert.Equal(new[] { -1, 1 }, wingEnamels.Select(p => p.Side).Order());
            }
            int strokes = make.Name.Sum(c => BodyParts.Glyphs[char.ToUpperInvariant(c)].Length);
            // A flat-faced stroke: its face, two sides and two ends.
            Assert.Equal(strokes * 10, words[0].Shape.TriangleCount);
            var all = bases.Concat(enamels).Concat(words).Concat(wingBases).Concat(wingEnamels).ToList();
            int badgeTriangles = all.Sum(p => p.Shape.TriangleCount);
            _out.WriteLine($"BADGE {preset} {choice} {make.Name} {badgeTriangles}");
            Assert.InRange(badgeTriangles, 1, 1200);
            foreach (var piece in all)
            {
                for (int t = 0; t < piece.Shape.TriangleCount; t++)
                {
                    var a = piece.Shape.Vertices[piece.Shape.Indices[t * 3]];
                    var b = piece.Shape.Vertices[piece.Shape.Indices[t * 3 + 1]];
                    var c = piece.Shape.Vertices[piece.Shape.Indices[t * 3 + 2]];
                    var n = Vector3.Cross(b - a, c - a);
                    Assert.True(n.Length() > 1e-8f, $"{preset}/{choice}/{make.Name}: {piece.Kind} has a zero-area face");
                    Assert.True(Vector3.Dot(Vector3.Normalize(n), piece.Outward[t]) > 0f,
                                $"{preset}/{choice}/{make.Name}: {piece.Kind} has an inward-wound face");
                }
                foreach (var v in piece.Shape.Vertices)
                {
                    var (dist, inside) = ToBodySurface(outline, fit, across, v);
                    Assert.True(dist >= -0.0005f && !(inside && dist < -0.0005f),
                                $"{preset}/{choice}/{make.Name}: {piece.Kind} sinks into the body at {v} (dist {dist:F4})");
                    Assert.True(dist <= 0.07f, $"{preset}/{choice}/{make.Name}: {piece.Kind} floats {dist:F3} m off the body");
                }
            }
            foreach (var p in bases)
            {
                float zc = p.Shape.Vertices.Average(v => v.Z);
                Assert.True(zc > half || zc < -half, $"{preset}/{choice}/{make.Name}: emblem not on an end face");
            }
            Assert.Contains(bases, p => p.Shape.Vertices.Average(v => v.Z) > half);
            Assert.Contains(bases, p => p.Shape.Vertices.Average(v => v.Z) < -half);
            Assert.All(words, p => Assert.True(p.Shape.Vertices.Average(v => v.Z) < -half));
            // The name never crosses a tail lamp: on a tail lit across its width it shrinks to the gap between them.
            foreach (var f in outline.Fittings.Where(f => f.End == "rear" && !f.Hidden
                         && f.Slot is MeasuredBody.Slot.TailLamp or MeasuredBody.Slot.Indicator))
                foreach (var v in words[0].Shape.Vertices)
                {
                    float x = f.Pair ? MathF.Abs(v.X) : v.X;
                    bool inLamp = x > f.X.X * across && x < f.X.Y * across && v.Y > f.Y.X && v.Y < f.Y.Y;
                    Assert.False(inLamp, $"{preset}/{choice}/{make.Name}: wordmark crosses a {f.Slot} at {v}");
                }
            foreach (var p in wingBases)
                Assert.All(p.Shape.Vertices, v => Assert.True(v.X * p.Side > 0f, "wing badge is on the wrong side"));
            // The Badge slot is the make's enamel and no livery or id paint can cover it.
            Assert.Equal(make.Enamel, CoatOf(body, MeasuredBody.Slot.Badge));
            Assert.Single(body.Coats, c => (c.Surfaces & (1u << (int)MeasuredBody.Slot.Badge)) != 0);
            Assert.Equal(0u, body.PopularSlots & (1u << (int)MeasuredBody.Slot.Badge));
            Assert.Equal("chrome", CoatOf(body, MeasuredBody.Slot.Chrome));
            Assert.Equal(0u, body.PopularSlots & (1u << (int)MeasuredBody.Slot.Chrome));
        }
    }

    [Fact]
    public void The_badge_slot_comes_last_after_trim_and_the_stroke_font_draws_every_capital()
    {
        var slots = Enum.GetValues<MeasuredBody.Slot>();
        Assert.Equal(MeasuredBody.Slot.Trim, slots[(int)MeasuredBody.Slot.Badge - 1]);
        Assert.Equal(MeasuredBody.Slot.Badge, slots[(int)MeasuredBody.Slot.Badge]);
        Assert.Equal(new[] { MeasuredBody.Slot.Seat, MeasuredBody.Slot.Dash, MeasuredBody.Slot.Carpet,
                             MeasuredBody.Slot.Headliner, MeasuredBody.Slot.Wheel },
                     slots.Skip((int)MeasuredBody.Slot.Seat).ToArray());
        Assert.Equal(26, BodyParts.Glyphs.Count);
        for (char c = 'A'; c <= 'Z'; c++)
        {
            Assert.True(BodyParts.Glyphs.TryGetValue(c, out var strokes), $"no glyph for {c}");
            Assert.InRange(strokes!.Length, 1, 8);
            Assert.All(strokes, s => Assert.True(s.X1 >= 0f && s.X1 <= 1f && s.Y1 >= 0f && s.Y1 <= 1f));
        }
        foreach (string name in MeasuredBody.Makes.Keys)
            foreach (char c in name.ToUpperInvariant())
                Assert.True(BodyParts.Glyphs.ContainsKey(c), $"{name}: no glyph for {c}");
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_new_part_face_faces_outward_and_is_outside_the_body(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        float across = fit.Width / outline.Width;
        var newSlots = new[] { MeasuredBody.Slot.Chrome, MeasuredBody.Slot.Rubber, MeasuredBody.Slot.MirrorGlass,
                               MeasuredBody.Slot.Plate, MeasuredBody.Slot.Trim, MeasuredBody.Slot.Badge,
                               MeasuredBody.Slot.Seat, MeasuredBody.Slot.Dash, MeasuredBody.Slot.Carpet,
                               MeasuredBody.Slot.Headliner, MeasuredBody.Slot.Wheel };
        foreach (var slot in newSlots)
            Assert.DoesNotContain(body.Mesh.TriangleSurface, s => s == (byte)slot);
        Assert.Equal(body.PartPieces.Sum(p => p.Shape.TriangleCount),
                     body.Fittings.Mounted!.Sum(m => m.Shape.TriangleCount));
        foreach (var piece in body.PartPieces)
        {
            for (int t = 0; t < piece.Shape.TriangleCount; t++)
            {
                var a = piece.Shape.Vertices[piece.Shape.Indices[t * 3]];
                var b = piece.Shape.Vertices[piece.Shape.Indices[t * 3 + 1]];
                var c = piece.Shape.Vertices[piece.Shape.Indices[t * 3 + 2]];
                var n = Vector3.Cross(b - a, c - a);
                Assert.True(n.Length() > 1e-8f, $"{preset}: {piece.Kind} has a zero-area face");
                Assert.True(Vector3.Dot(Vector3.Normalize(n), piece.Outward[t]) > 0f,
                            $"{preset}: {piece.Kind} has an inward-wound face");
            }
            // Cabin pieces belong inside the shell: their own guard checks that they stay in the skin and above the
            // floor, the inverse of the exterior parts' outside-and-near-the-skin check.
            if (BodyParts.IsCabin(piece.Kind)) continue;
            if (piece.Kind is BodyParts.Kind.LampBezel or BodyParts.Kind.LampLens
                or BodyParts.Kind.LampReflector or BodyParts.Kind.LampRecess) continue;
            float maxAllowed = piece.Kind switch
            {
                BodyParts.Kind.Aerial => 1.2f,
                BodyParts.Kind.MirrorHousing or BodyParts.Kind.MirrorGlass or BodyParts.Kind.MirrorStalk => 0.60f,
                BodyParts.Kind.Plate or BodyParts.Kind.PlateFrame or BodyParts.Kind.PlateLamp
                    or BodyParts.Kind.PlateLampLens => 0.18f,
                BodyParts.Kind.BonnetOrnament => 0.12f,
                _ => 0.07f,
            };
            float nearest = float.MaxValue;
            foreach (var v in piece.Shape.Vertices)
            {
                var (dist, _) = ToBodySurface(outline, fit, across, v);
                Assert.True(dist >= -0.012f, $"{preset}: {piece.Kind} sinks {-dist * 1000f:F1} mm into the body at {v}");
                Assert.True(dist <= maxAllowed, $"{preset}: {piece.Kind} floats {dist * 100f:F1} cm off the body at {v}");
                nearest = MathF.Min(nearest, MathF.Max(dist, 0f));
            }
            Assert.True(nearest <= maxAllowed, $"{preset}: {piece.Kind} has no outward vertex near the body (nearest {nearest}, {piece.Shape.Vertices[0]})");
            if (piece.Kind is BodyParts.Kind.Wiper or BodyParts.Kind.Handle or BodyParts.Kind.HandleRecess
                or BodyParts.Kind.Lock or BodyParts.Kind.PlateFrame or BodyParts.Kind.Aerial
                || piece.Kind.ToString().EndsWith("Trim") || piece.Kind is BodyParts.Kind.WindowSurround
                or BodyParts.Kind.DripRail or BodyParts.Kind.BeltMoulding or BodyParts.Kind.RockerMoulding
                or BodyParts.Kind.ArchLip)
                Assert.True(nearestLookup(piece, outline, fit, across) <= 0.06f,
                            $"{preset}: {piece.Kind} does not meet the body");
        }
    }

    private static float nearestLookup(BodyParts.Piece piece, MeasuredBody.Outline outline, MeasuredBody.Fit fit, float across)
    {
        float best = float.MaxValue;
        foreach (var v in piece.Shape.Vertices)
        {
            var (d, _) = ToBodySurface(outline, fit, across, v);
            best = MathF.Min(best, MathF.Max(d, 0f));
        }
        return best;
    }

    // Distance from a point to the body's loft surface (checked at nearby stations so steep noses and roofs are not
    // overestimated), and whether the point is inside the solid at its own station (a negative distance there is the
    // depth below the nearest surface edge).
    private static (float Distance, bool Inside) ToBodySurface(MeasuredBody.Outline o, MeasuredBody.Fit fit,
                                                               float across, Vector3 p)
    {
        float half = fit.Length * 0.5f;
        float zc = Math.Clamp(p.Z, -half, half);
        float sOwn = Math.Clamp(BodyParts.SOfZ(o, fit, zc), o.RearTip, o.FrontTip);
        float zOwn = MeasuredBody.ZOf(o, fit, sOwn);
        float x = MathF.Abs(p.X), y = p.Y;
        var own = MeasuredBody.RightHalf(o, sOwn, zOwn, fit, across);
        if (MathF.Abs(p.Z) <= half + 1e-4f && InsidePoly(own, x, y))
        {
            float depth = MinPolyDistance(own, x, y);
            return (-depth, true);
        }
        float Eval(float stationS)
        {
            float s = Math.Clamp(stationS, o.RearTip, o.FrontTip);
            float z = MeasuredBody.ZOf(o, fit, s);
            var r = MeasuredBody.RightHalf(o, s, z, fit, across);
            float dz = MathF.Abs(p.Z - z);
            if (MathF.Abs(p.Z) > half && InsidePoly(r, x, y)) return dz;
            float d = MinPolyDistance(r, x, y);
            return MathF.Sqrt(d * d + dz * dz);
        }
        float best = float.MaxValue, bestOffset = 0f;
        for (int k = -12; k <= 12; k++)
        {
            float offset = k * 0.025f;
            float cand = Eval(sOwn + offset);
            if (cand < best) { best = cand; bestOffset = offset; }
        }
        for (int k = -12; k <= 12; k++)
        {
            float cand = Eval(sOwn + bestOffset + k * 0.002f);
            if (cand < best) best = cand;
        }
        return (best, false);
    }

    private static bool InsidePoly(Vector2[] r, float x, float y)
    {
        bool inside = false;
        for (int i = 0, j = r.Length - 1; i < r.Length; j = i++)
        {
            var a = r[i]; var b = r[j];
            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    private static float MinPolyDistance(Vector2[] r, float x, float y)
    {
        float min = float.MaxValue;
        for (int i = 0; i < r.Length - 1; i++) min = MathF.Min(min, SegmentDistance(x, y, r[i], r[i + 1]));
        return MathF.Min(min, SegmentDistance(x, y, r[^1], r[0]));
    }

    private static float SegmentDistance(float x, float y, Vector2 a, Vector2 c)
    {
        float dx = c.X - a.X, dy = c.Y - a.Y, len2 = dx * dx + dy * dy;
        float t = len2 <= 1e-12f ? 0f : Math.Clamp(((x - a.X) * dx + (y - a.Y) * dy) / len2, 0f, 1f);
        float px = a.X + dx * t - x, py = a.Y + dy * t - y;
        return MathF.Sqrt(px * px + py * py);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Building_a_body_twice_gives_the_same_parts(string preset, string choice)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        var a = MeasuredBody.For(preset, choice, fit, "Steel")!;
        var b = MeasuredBody.For(preset, choice, fit, "Steel")!;
        Assert.Equal(a.PartPieces.Select(p => (p.Kind, p.Slot, p.Door, p.Side, p.Shape.Hash)),
                     b.PartPieces.Select(p => (p.Kind, p.Slot, p.Door, p.Side, p.Shape.Hash)));
        Assert.Equal(a.Fittings.Mounted!.Select(m => (m.Door, m.Slot, m.Shape.Hash)),
                     b.Fittings.Mounted!.Select(m => (m.Door, m.Slot, m.Shape.Hash)));
    }

    [Fact]
    public void Parts_on_a_door_swing_with_it_about_the_same_hinge()
    {
        var outline = MeasuredBody.Bodies["sedan"];
        var vehicle = MachineRegistry.VehicleFor("charger440");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var made = BodyParts.Build(outline, fit, MeasuredBody.FittingsOf(outline, fit).Doors);
        var doors = MeasuredBody.FittingsOf(outline, fit).Doors;
        var swung = made.Pieces.Where(p => p.Door >= 0).ToList();
        Assert.Contains(swung, p => p.Kind == BodyParts.Kind.Handle);
        Assert.Contains(swung, p => p.Kind == BodyParts.Kind.Lock);
        Assert.Contains(swung, p => p.Kind == BodyParts.Kind.MirrorGlass);
        Assert.Contains(swung, p => p.Kind == BodyParts.Kind.WindowSurround);
        const float angle = 0.5f;
        foreach (var piece in swung)
        {
            var door = doors[piece.Door];
            var (at, turn) = CarFittings.Swing(door, angle);
            Assert.NotEqual(Quaternion.Identity, turn);
            var panel = new List<Part>();
            CarFittings.Swung(door, angle, 0, CarLights.Inside, panel);
            Assert.Equal(panel[0].Turn, turn);
            var c = piece.Shape.Vertices.Aggregate(Vector3.Zero, (s, v) => s + v) / piece.Shape.Vertices.Length;
            var moved = at + Vector3.Transform(c, turn);
            float r0 = MathF.Sqrt((c.X - door.HingeX) * (c.X - door.HingeX) + (c.Z - door.HingeZ) * (c.Z - door.HingeZ));
            float r1 = MathF.Sqrt((moved.X - door.HingeX) * (moved.X - door.HingeX) + (moved.Z - door.HingeZ) * (moved.Z - door.HingeZ));
            Assert.Equal(r0, r1, 3);
            Assert.Equal(c.Y, moved.Y, 3);
            Assert.True((moved.X - c.X) * door.Side > 0.005f,
                        $"door part {piece.Kind} side {door.Side} moved {moved.X - c.X:F3} at centroid {c} hinge {door.HingeX}/{door.HingeZ}");
        }
    }

    // The picture drew the mounted parts' shared vertices with a corner's normals, and turned away every triangle whose
    // borrowed normals disagreed with it: shut lines drew as one wedge a segment (stills, 2026-12-20).
    [Theory, MemberData(nameof(Presets))]
    public void Every_mounted_part_is_drawn_with_a_normal_a_corner_and_no_face_turned_away(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
        Assert.NotNull(body.Fittings.Mounted);
        foreach (var part in body.Fittings.Mounted!)
        {
            var (at, normals, order) = WorldPicture.Flat.Corners(part.Shape);
            Assert.Equal(part.Shape.Indices.Length, at.Length);
            Assert.Equal(at.Length, normals.Length);
            for (int t = 0; t + 2 < order.Length; t += 3)
            {
                Vector3 a = at[order[t]], b = at[order[t + 1]], c = at[order[t + 2]];
                var face = Vector3.Cross(b - a, c - a);
                if (face.LengthSquared() < 1e-14f) continue;
                Assert.True(Vector3.Dot(face, normals[order[t]] + normals[order[t + 1]] + normals[order[t + 2]]) >= 0f,
                            $"{preset}/{choice}: slot {part.Slot} triangle {t / 3} would be turned away");
            }
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void All_the_parts_fit_a_few_thousand_triangles(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
        int total = body.PartPieces.Where(p => !BodyParts.IsCabin(p.Kind)).Sum(p => p.Shape.TriangleCount);
        _out.WriteLine($"TRI {preset} {total} " + string.Join(" ",
            body.PartPieces.Where(p => !BodyParts.IsCabin(p.Kind)).GroupBy(p => p.Kind).OrderByDescending(g => g.Sum(p => p.Shape.TriangleCount))
                .Select(g => $"{g.Key}={g.Sum(p => p.Shape.TriangleCount)}")));
        // The exterior parts guard counts only the exterior parts: the transit bus is the most, 4,466 with RIDGEBACK
        // in flat-faced letters (2026-12-21). Cabins are inside the shell and have their own 3,000 triangle limit.
        Assert.InRange(total, 1, 4600);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_cabin_stays_under_three_thousand_triangles(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
        int total = body.PartPieces.Where(p => BodyParts.IsCabin(p.Kind)).Sum(p => p.Shape.TriangleCount);
        if (MeasuredBody.CabinOf(choice) == null) Assert.Equal(0, total);
        else Assert.InRange(total, 1, 2999);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_built_body_has_its_panel_gaps_round_doors_bonnet_boot_and_fuel_flap(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        var pieces = body.PartPieces;
        var doorGaps = pieces.Where(p => p.Kind == BodyParts.Kind.DoorGap).ToList();
        int nDoors = outline.Doors.Length;
        Assert.Equal(2 * nDoors, doorGaps.Count);
        Assert.Equal(Enumerable.Range(0, 2 * nDoors).Order(), doorGaps.Select(d => d.Door).Order());
        foreach (int side in new[] { -1, 1 })
            Assert.Equal(nDoors, doorGaps.Count(d => d.Side == side));
        // The doors that open keep their hinge and rear edge on the gap lines.
        foreach (var gap in doorGaps)
        {
            var panel = body.Fittings.Doors[gap.Door];
            float zMax = gap.Shape.Vertices.Max(v => v.Z), zMin = gap.Shape.Vertices.Min(v => v.Z);
            Assert.InRange(panel.HingeZ - zMax, -0.11f, 0.03f);
            Assert.InRange((panel.HingeZ - panel.Width) - zMin, -0.11f, 0.03f);
        }
        bool hasBonnet = outline.FrontTip - outline.Windscreen.Y >= 0.10f;
        Assert.Equal(hasBonnet ? 1 : 0, pieces.Count(p => p.Kind == BodyParts.Kind.BonnetGap));
        Assert.Equal(1, pieces.Count(p => p.Kind == BodyParts.Kind.BootGap));
        Assert.Equal(1, pieces.Count(p => p.Kind == BodyParts.Kind.FuelFlapGap));
        var gaps = pieces.Where(p => p.Kind is BodyParts.Kind.DoorGap or BodyParts.Kind.BonnetGap
                                         or BodyParts.Kind.BootGap or BodyParts.Kind.FuelFlapGap).ToList();
        Assert.All(gaps, g =>
        {
            Assert.Equal(MeasuredBody.Slot.Trim, g.Slot);
            Assert.Equal(0u, body.PopularSlots & (1u << (int)MeasuredBody.Slot.Trim));
            Assert.InRange(g.Width, 0.003f, 0.005f);
            Assert.True(g.Shape.TriangleCount > 0);
        });
        Assert.Equal("trim black", CoatOf(body, MeasuredBody.Slot.Trim));
    }

    private static readonly Dictionary<string, int> TriangleBaseline = new()
    {
        ["coupe1969"] = 11934, ["saloon2011"] = 12386, ["police1986"] = 11676, ["saloon1984"] = 11880,
        ["landau1984"] = 11158, ["aero1995"] = 11188, ["hatch1983"] = 9442, ["compact1995"] = 9996,
        ["coupe1995"] = 9668, ["estate1985"] = 11296, ["pickup1982"] = 11942, ["pickup1995"] = 12148,
        ["pickup"] = 12974, ["van"] = 13604, ["schoolbus"] = 22708, ["transitbus"] = 24858,
        ["minivan1995"] = 10852,
    };

    [Theory, MemberData(nameof(Presets))]
    public void Every_built_body_stays_under_one_and_a_half_its_old_triangles(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
        int total = body.Mesh.TriangleCount + body.PartPieces.Sum(p => p.Shape.TriangleCount);
        _out.WriteLine($"TOTAL {preset} {choice} {total}");
        Assert.True(TriangleBaseline.TryGetValue(choice, out int baseline), $"{choice} has no baseline");
        Assert.True(total <= baseline * 1.6, $"{preset}/{choice}: {total} triangles against {baseline} before");
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_lamp_sits_in_a_recess_with_its_bezel_lens_and_reflector(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var faces = MeasuredBody.LampFaces(outline, fit);
        var pieces = body.PartPieces;
        var lenses = pieces.Where(p => p.Kind == BodyParts.Kind.LampLens).ToList();
        var reflectors = pieces.Where(p => p.Kind == BodyParts.Kind.LampReflector).ToList();
        var bezels = pieces.Where(p => p.Kind == BodyParts.Kind.LampBezel).ToList();
        var recesses = pieces.Where(p => p.Kind == BodyParts.Kind.LampRecess).ToList();
        Assert.Equal(faces.Count, lenses.Count);
        Assert.Equal(faces.Count, reflectors.Count);
        Assert.Equal(faces.Count, bezels.Count);
        Assert.Equal(faces.Count, recesses.Count);
        float half = fit.Length / 2f;
        bool early = outline.Year < 1987;
        foreach (var face in faces)
        {
            bool front = face.Front;
            int side = face.Side;
            float cx = (face.X0 + face.X1) * 0.5f, cy = (face.Y0 + face.Y1) * 0.5f;
            var lens = lenses.Single(l => MathF.Sign(l.Shape.Vertices.Average(v => v.Z)) == (front ? 1 : -1)
                                          && l.Shape.Vertices.Average(v => v.X) * side > 0f
                                          && MathF.Abs(l.Shape.Vertices.Average(v => v.X) - cx) < 0.02f
                                          && MathF.Abs(l.Shape.Vertices.Average(v => v.Y) - cy) < 0.02f);
            Assert.Equal(face.Slot, lens.Slot);
            // The lens is behind the body's end surface; its reflector is a few centimetres behind it.
            foreach (var v in lens.Shape.Vertices)
                Assert.True(MathF.Abs(v.Z) < half - 0.003f, $"{preset}/{choice}: lens at {v} is not behind the end");
            var reflector = reflectors.Single(r => MathF.Sign(r.Shape.Vertices.Average(v => v.Z)) == (front ? 1 : -1)
                                                   && r.Shape.Vertices.Average(v => v.X) * side > 0f
                                                   && MathF.Abs(r.Shape.Vertices.Average(v => v.X) - cx) < 0.02f
                                                   && MathF.Abs(r.Shape.Vertices.Average(v => v.Y) - cy) < 0.02f);
            Assert.Equal(MeasuredBody.Slot.Chrome, reflector.Slot);
            float lensDepth = half - lens.Shape.Vertices.Average(v => MathF.Abs(v.Z));
            float reflectorDepth = half - reflector.Shape.Vertices.Average(v => MathF.Abs(v.Z));
            Assert.InRange(lensDepth, 0.002f, half - 0.002f);
            Assert.True(reflectorDepth - lensDepth >= 0.015f, $"{preset}/{choice}: reflector is only {(reflectorDepth - lensDepth) * 1000f:F0} mm behind the lens");
            var bezel = bezels.Single(b => MathF.Sign(b.Shape.Vertices.Average(v => v.Z)) == (front ? 1 : -1)
                                           && b.Shape.Vertices.Average(v => v.X) * side > 0f
                                           && MathF.Abs(b.Shape.Vertices.Average(v => v.X) - cx) < 0.03f
                                           && MathF.Abs(b.Shape.Vertices.Average(v => v.Y) - cy) < 0.03f);
            Assert.Equal(early ? MeasuredBody.Slot.Chrome : MeasuredBody.Slot.Panel, bezel.Slot);
            Assert.Equal(MeasuredBody.Slot.Trim, recesses.First(r => MathF.Sign(r.Shape.Vertices.Average(v => v.Z)) == (front ? 1 : -1)
                                                                      && MathF.Abs(r.Shape.Vertices.Average(v => v.X) * side - MathF.Abs(cx)) < 0.03f
                                                                      && MathF.Abs(r.Shape.Vertices.Average(v => v.Y) - cy) < 0.03f).Slot);
        }
        // The hidden pop-up coupe draws no head-lamp lens.
        if (choice == "coupe1995")
            Assert.DoesNotContain(lenses, l => l.Slot == MeasuredBody.Slot.HeadLamp);
        // Rounded 1990s ends sweep the lens back toward its outer edge; flat ends keep a flat lens.
        if (choice is "aero1995" or "compact1995")
        {
            var head = lenses.Where(l => l.Slot == MeasuredBody.Slot.HeadLamp).OrderBy(l => l.Shape.Vertices.Average(v => v.X)).First();
            float zRange = head.Shape.Vertices.Max(v => v.Z) - head.Shape.Vertices.Min(v => v.Z);
            Assert.True(zRange > 0.004f, $"{preset}/{choice}: the composite headlamp does not follow the rounded end in plan ({zRange * 1000f:F1} mm)");
        }
        else if (choice is "saloon1984" or "pickup1982")
        {
            var head = lenses.Where(l => l.Slot == MeasuredBody.Slot.HeadLamp).First();
            float zRange = head.Shape.Vertices.Max(v => v.Z) - head.Shape.Vertices.Min(v => v.Z);
            Assert.True(zRange < 0.001f, $"{preset}/{choice}: a sealed beam lens is swept ({zRange * 1000f:F1} mm)");
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Lamp_positions_that_CarFittings_uses_have_not_moved(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        float across = fit.Width / outline.Width, half = fit.Length / 2f;
        int at = 0;
        foreach (var f in outline.Fittings)
        {
            if (f.Slot is not (MeasuredBody.Slot.HeadLamp or MeasuredBody.Slot.TailLamp or MeasuredBody.Slot.Indicator)) continue;
            bool front = f.End == "front";
            float reach = f.Proud + CarFittings.FaceDepth / 2f - 0.01f;
            float z = front ? half + reach : -half - reach;
            float x, y;
            if (f.Hidden && f.At is { } hiddenAt) { z = MeasuredBody.ZOf(outline, fit, hiddenAt); x = (f.X.X + f.X.Y) * 0.5f * across; y = (f.Y.X + f.Y.Y) * 0.5f; }
            else
            {
                var right = MeasuredBody.RightHalf(outline, front ? outline.FrontTip : outline.RearTip, front ? half : -half, fit, across);
                Vector2 belt = right[5], widest = right[6];
                float top = MathF.Min(f.Y.Y, belt.Y - 0.01f);
                float t = Math.Clamp((belt.Y - top) / MathF.Max(belt.Y - widest.Y, 1e-4f), 0f, 1f);
                float outer = MathF.Min(f.X.Y * across, belt.X + (widest.X - belt.X) * t - 0.01f);
                x = (f.X.X * across + outer) * 0.5f;
                y = (f.Y.X + top) * 0.5f;
            }
            foreach (float atX in f.Pair ? new[] { -x, x } : new[] { x })
            {
                var lamp = body.Fittings.Lamps[at++];
                Assert.InRange(MathF.Abs(lamp.At.X - atX), 0f, 0.01f);
                Assert.InRange(MathF.Abs(lamp.At.Y - y), 0f, 0.01f);
                Assert.InRange(MathF.Abs(lamp.At.Z - z), 0f, 0.01f);
                if (f.Slot == MeasuredBody.Slot.TailLamp)
                {
                    var rev = body.Fittings.Lamps[at++];
                    Assert.InRange(MathF.Abs(rev.At.Z - z), 0f, 0.01f);
                }
            }
        }
        Assert.Equal(body.Fittings.Lamps.Count, at);
    }

    [Theory, MemberData(nameof(Presets))]
    public void No_new_part_vertex_sits_inside_a_tyre(string preset, string choice)
    {
        var (body, _) = Build(preset, choice);
        var newKinds = new HashSet<BodyParts.Kind>
        {
            BodyParts.Kind.DoorGap, BodyParts.Kind.BonnetGap, BodyParts.Kind.BootGap, BodyParts.Kind.FuelFlapGap,
            BodyParts.Kind.LampBezel, BodyParts.Kind.LampLens, BodyParts.Kind.LampReflector, BodyParts.Kind.LampRecess,
            BodyParts.Kind.ArchLip, BodyParts.Kind.FritBand,
        };
        foreach (var wheel in VehicleWheels.Of(MachineRegistry.VehicleFor(preset)))
            foreach (var piece in body.PartPieces.Where(p => newKinds.Contains(p.Kind)))
                foreach (var v in piece.Shape.Vertices)
                {
                    if (MathF.Abs(v.X - wheel.X) >= wheel.Width / 2f) continue;
                    float radial = new Vector2(v.Z - wheel.Z, v.Y - wheel.Y).Length();
                    Assert.True(radial >= wheel.Radius - 1e-4f, $"{preset}/{choice}: {piece.Kind} at {v} is inside a tyre at {wheel.Z}");
                }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_cabin_piece_is_inside_the_skin_above_the_floor_and_faces_outward(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        float across = fit.Width / outline.Width;
        var space = BodyParts.SpaceOf(outline, fit);
        var cabin = body.PartPieces.Where(p => BodyParts.IsCabin(p.Kind)).ToList();
        if (space == null)
        {
            Assert.Empty(cabin);
            return;
        }
        Assert.NotEmpty(cabin);
        foreach (var piece in cabin)
        {
            for (int t = 0; t < piece.Shape.TriangleCount; t++)
            {
                var a = piece.Shape.Vertices[piece.Shape.Indices[t * 3]];
                var b = piece.Shape.Vertices[piece.Shape.Indices[t * 3 + 1]];
                var c = piece.Shape.Vertices[piece.Shape.Indices[t * 3 + 2]];
                var n = Vector3.Cross(b - a, c - a);
                Assert.True(Vector3.Dot(Vector3.Normalize(n), piece.Outward[t]) > 0f,
                            $"{preset}/{choice}: {piece.Kind} has an inward-wound face");
            }
            foreach (var v in piece.Shape.Vertices)
            {
                var (dist, inside) = ToBodySurface(outline, fit, across, v);
                Assert.True(inside, $"{preset}/{choice}: {piece.Kind} at {v} is outside the skin (distance {dist:F3}, side {space.SideAt(v.Z, v.Y):F3}, fit wide {fit.Width:F3}/{outline.Width:F3}, side {piece.Side}, door {piece.Door})");
                Assert.True(v.Y > space.FloorAt(v.Z) + 0.002f,
                            $"{preset}/{choice}: {piece.Kind} at {v} is below the floor {space.FloorAt(v.Z):F3}");
            }
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Seats_stand_between_the_axles_behind_the_windscreen_and_under_the_roof_with_head_room(
        string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var space = BodyParts.SpaceOf(outline, fit);
        if (space == null)
        {
            Assert.DoesNotContain(body.PartPieces, p => p.Kind is BodyParts.Kind.SeatCushion or BodyParts.Kind.SeatBack);
            return;
        }
        var rows = BodyParts.RowLayouts(space);
        Assert.Equal(space.Spec.Rear == null ? 1 : 2, rows.Count);
        Assert.True(rows[0].Front);
        if (rows.Count == 2) Assert.False(rows[1].Front);
        int cushions = 0, backs = 0, headrests = 0, runners = 0;
        foreach (var row in rows)
        {
            Assert.True(row.Z < space.WindscreenFootZ - 0.10f,
                        $"{preset}/{choice}: row H-point {row.Z:F3} is not behind the windscreen foot {space.WindscreenFootZ:F3}");
            Assert.InRange(row.Z, fit.Rear.Z + 0.02f, fit.Front.Z - 0.02f);
            Assert.True(row.Z - 0.13f >= fit.Rear.Z && row.Z + row.Row.CushionLength - 0.13f <= fit.Front.Z,
                        $"{preset}/{choice}: {(row.Front ? "front" : "rear")} cushion base is outside the axles");
            Assert.True(row.Headroom >= 0.55f,
                        $"{preset}/{choice}: {(row.Front ? "front" : "rear")} row head room {row.Headroom:F3} m from the H-point to the headliner is too small (z {row.Z:F2}, cushion top {row.CushionTop:F2}, foot {space.WindscreenFootZ:F2}, rear axle {fit.Rear.Z:F2}, x {row.CeilingX:F2})");
            bool bench = row.Kind == "bench";
            cushions += bench ? 1 : 2;
            backs += bench && !(row.SplitBack && row.Width > 0.80f) ? 1 : 2;
            if (row.HeadRestraints && row.HeadHeight > 0.04f) headrests += 2;
            runners += bench ? 2 : 4;
        }
        var pieces = body.PartPieces;
        Assert.Equal(cushions, pieces.Count(p => p.Kind == BodyParts.Kind.SeatCushion));
        Assert.Equal(backs, pieces.Count(p => p.Kind == BodyParts.Kind.SeatBack));
        Assert.Equal(headrests, pieces.Count(p => p.Kind == BodyParts.Kind.HeadRestraint));
        Assert.Equal(runners, pieces.Count(p => p.Kind == BodyParts.Kind.SeatRunner));
        foreach (var piece in pieces.Where(p => p.Kind is BodyParts.Kind.SeatCushion or BodyParts.Kind.SeatBack
                                                    or BodyParts.Kind.HeadRestraint or BodyParts.Kind.HeadRestraintPost
                                                    or BodyParts.Kind.SeatRunner))
        {
            foreach (var v in piece.Shape.Vertices)
            {
                // Cushions and their runners stand between the axles; a backrest leans over the rear axle under the
                // roof, and every seat part stays behind the windscreen foot and below the headliner.
                if (piece.Kind is BodyParts.Kind.SeatCushion or BodyParts.Kind.SeatRunner)
                    Assert.True(v.Z >= fit.Rear.Z - 1e-3f && v.Z <= fit.Front.Z + 1e-3f,
                                $"{preset}/{choice}: {piece.Kind} at {v} is outside the axles {fit.Rear.Z:F2}..{fit.Front.Z:F2}");
                Assert.True(v.Z < space.WindscreenFootZ,
                            $"{preset}/{choice}: {piece.Kind} at {v} is ahead of the windscreen foot");
                Assert.True(v.Y <= space.CeilingAt(v.X, v.Z) + 1e-3f,
                            $"{preset}/{choice}: {piece.Kind} at {v} stands above the headliner");
            }
        }
        // The split bench back is two pads with a small gap around the centre line.
        if (rows.Any(r => r.Kind == "bench" && r.SplitBack && r.Width > 0.80f))
        {
            var splitRow = rows.First(r => r.Kind == "bench" && r.SplitBack && r.Width > 0.80f);
            var rowBacks = pieces.Where(p => p.Kind == BodyParts.Kind.SeatBack)
                .Where(p => p.Shape.Vertices.Average(v => v.Z) is var z
                    && MathF.Abs(z - (splitRow.Z - 0.20f)) < 0.25f).ToList();
            Assert.True(rowBacks.Count >= 2, $"{preset}/{choice}: the split bench has no split back");
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_cabin_has_a_dash_console_vents_shifter_and_glovebox_line(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var space = BodyParts.SpaceOf(outline, fit);
        var pieces = body.PartPieces;
        if (space == null)
        {
            Assert.DoesNotContain(pieces, p => p.Kind is BodyParts.Kind.Dashboard or BodyParts.Kind.CentreStack
                or BodyParts.Kind.Console or BodyParts.Kind.Vent or BodyParts.Kind.DoorCard);
            return;
        }
        var dash = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.Dashboard);
        Assert.Equal(MeasuredBody.Slot.Dash, dash.Slot);
        float foot = space.WindscreenFootZ;
        Assert.True(dash.Shape.Vertices.Max(v => v.Z) <= foot + 0.02f, $"{preset}/{choice}: dash is ahead of the windscreen foot");
        Assert.True(dash.Shape.Vertices.Min(v => v.Z) < foot - space.Spec.DashDepth * 0.5f,
                    $"{preset}/{choice}: dash is too shallow");
        var rows = BodyParts.RowLayouts(space);
        var wheel = BodyParts.DriverWheel(space, rows[0]);
        var hood = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.BinnacleHood);
        Assert.True(hood.Shape.Vertices.Average(v => v.Z) > wheel.Hub.Z,
                    $"{preset}/{choice}: binnacle hood is not in front of the wheel");
        Assert.True(MathF.Abs(hood.Shape.Vertices.Average(v => v.X) - wheel.DriverX) < 0.25f);
        Assert.Single(pieces, p => p.Kind == BodyParts.Kind.CentreStack);
        Assert.Single(pieces, p => p.Kind == BodyParts.Kind.Console);
        Assert.Contains(pieces, p => p.Kind == BodyParts.Kind.Shifter);
        var glove = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.GloveLine);
        Assert.Equal(MeasuredBody.Slot.Trim, glove.Slot);
        float passenger = space.Rhd ? -1f : 1f;
        Assert.True(glove.Shape.Vertices.Average(v => v.X) * passenger > 0f,
                    $"{preset}/{choice}: glovebox line is on the driver's side");
        var vents = pieces.Where(p => p.Kind == BodyParts.Kind.Vent).ToList();
        var frames = pieces.Where(p => p.Kind == BodyParts.Kind.VentFrame).ToList();
        Assert.Equal(4, vents.Count);
        Assert.Equal(4, frames.Count);
        Assert.All(vents, v => Assert.Equal(MeasuredBody.Slot.Trim, v.Slot));
        Assert.All(frames, f => Assert.Equal(MeasuredBody.Slot.Dash, f.Slot));
        foreach (var vent in vents)
        {
            Vector3 vc = vent.Shape.Vertices.Aggregate(Vector3.Zero, (s, v) => s + v) / vent.Shape.Vertices.Length;
            var frame = frames.OrderBy(f =>
            {
                Vector3 fc = f.Shape.Vertices.Aggregate(Vector3.Zero, (s, v) => s + v) / f.Shape.Vertices.Length;
                return Vector3.Distance(fc, vc);
            }).First();
            float vh = vent.Shape.Vertices.Max(v => v.Y) - vent.Shape.Vertices.Min(v => v.Y);
            if (vh < 0.002f)
                Assert.True(frame.Shape.Vertices.Max(v => v.Y) > vent.Shape.Vertices.Max(v => v.Y) + 0.004f,
                            $"{preset}/{choice}: dash-top vent is not recessed below its frame");
            else
                Assert.True(frame.Shape.Vertices.Min(v => v.Z) < vent.Shape.Vertices.Min(v => v.Z) - 0.004f,
                            $"{preset}/{choice}: stack vent is not recessed behind its frame");
        }
        var shifter = pieces.Where(p => p.Kind == BodyParts.Kind.Shifter).ToList();
        Assert.NotEmpty(shifter);
        float shifterX = shifter.SelectMany(p => p.Shape.Vertices).Average(v => v.X);
        if (space.Spec.ShifterFor(space.Year) == "floor")
            Assert.InRange(shifterX, -0.2f, 0.2f);
        else
            Assert.True(shifterX * wheel.DriverX > 0f && MathF.Abs(shifterX - wheel.DriverX) < 0.35f,
                        $"{preset}/{choice}: column shifter is not beside the column");
    }

    [Theory, MemberData(nameof(Presets))]
    public void Door_cards_and_their_fittings_are_on_every_door_and_swing_with_it(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var space = BodyParts.SpaceOf(outline, fit);
        var pieces = body.PartPieces;
        if (space == null)
        {
            Assert.DoesNotContain(pieces, p => p.Kind == BodyParts.Kind.DoorCard);
            return;
        }
        int nDoors = outline.Doors.Length;
        var cards = pieces.Where(p => p.Kind == BodyParts.Kind.DoorCard).ToList();
        bool early = outline.Year < 1990;
        if (nDoors == 0)
        {
            Assert.Equal(2, cards.Count);
            Assert.All(cards, c => Assert.Equal(-1, c.Door));
            Assert.Equal(2, pieces.Count(p => p.Kind == BodyParts.Kind.ArmRest && p.Door == -1));
            Assert.Equal(2, pieces.Count(p => p.Kind == BodyParts.Kind.DoorPull && p.Door == -1));
            Assert.Equal(2, pieces.Count(p => p.Kind == (early ? BodyParts.Kind.WindowCrank : BodyParts.Kind.SwitchPod) && p.Door == -1));
            return;
        }
        Assert.Equal(2 * nDoors, cards.Count);
        Assert.Equal(Enumerable.Range(0, 2 * nDoors).Order(), cards.Select(c => c.Door).Order());
        foreach (int side in new[] { -1, 1 })
            Assert.Equal(nDoors, cards.Count(c => c.Side == side));
        for (int door = 0; door < 2 * nDoors; door++)
        {
            Assert.Contains(pieces, p => p.Kind == BodyParts.Kind.ArmRest && p.Door == door);
            Assert.Contains(pieces, p => p.Kind == BodyParts.Kind.DoorPull && p.Door == door);
            if (early)
            {
                Assert.Contains(pieces, p => p.Kind == BodyParts.Kind.WindowCrank && p.Door == door);
                Assert.DoesNotContain(pieces, p => p.Kind == BodyParts.Kind.SwitchPod && p.Door == door);
            }
            else
            {
                Assert.Contains(pieces, p => p.Kind == BodyParts.Kind.SwitchPod && p.Door == door);
                Assert.DoesNotContain(pieces, p => p.Kind == BodyParts.Kind.WindowCrank && p.Door == door);
            }
        }
        var doorPanels = body.Fittings.Doors;
        foreach (var piece in pieces.Where(p => p.Door >= 0 && BodyParts.IsCabin(p.Kind)))
        {
            var panel = doorPanels[piece.Door];
            var c = piece.Shape.Vertices.Aggregate(Vector3.Zero, (s, v) => s + v) / piece.Shape.Vertices.Length;
            var (at, turn) = CarFittings.Swing(panel, 0.5f);
            var moved = at + Vector3.Transform(c, turn);
            float r0 = MathF.Sqrt((c.X - panel.HingeX) * (c.X - panel.HingeX) + (c.Z - panel.HingeZ) * (c.Z - panel.HingeZ));
            float r1 = MathF.Sqrt((moved.X - panel.HingeX) * (moved.X - panel.HingeX) + (moved.Z - panel.HingeZ) * (moved.Z - panel.HingeZ));
            Assert.Equal(r0, r1, 3);
            Assert.Equal(c.Y, moved.Y, 3);
            Assert.True((moved.X - c.X) * panel.Side > 0.003f,
                        $"{preset}/{choice}: {piece.Kind} on door {piece.Door} does not swing outward");
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_cabin_has_a_steering_wheel_on_the_driver_side_and_a_rear_view_mirror(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var space = BodyParts.SpaceOf(outline, fit);
        var pieces = body.PartPieces;
        if (space == null)
        {
            Assert.DoesNotContain(pieces, p => p.Kind is BodyParts.Kind.SteeringWheel or BodyParts.Kind.RearViewGlass);
            return;
        }
        var rows = BodyParts.RowLayouts(space);
        var front = rows.First(r => r.Front);
        var wheel = BodyParts.DriverWheel(space, front);
        int driverSign = space.Rhd ? 1 : -1;
        Assert.True(wheel.DriverX * driverSign > 0.05f, $"{preset}/{choice}: wheel is not on the driver's side");
        Assert.True(wheel.Hub.Z > front.Z, $"{preset}/{choice}: wheel is not in front of the driver's seat");
        if (front.Kind == "bucket")
            Assert.Equal(driverSign * front.Offset, wheel.DriverX, 3);
        else
            Assert.InRange(MathF.Abs(wheel.DriverX), 0.05f, front.Width / 2f);
        Assert.InRange(wheel.Hub.Y, front.CushionTop + 0.15f, space.CeilingAt(wheel.DriverX, wheel.Hub.Z) - 0.10f);

        var rim = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.SteeringWheel);
        Assert.Equal(MeasuredBody.Slot.Wheel, rim.Slot);
        float spanX = rim.Shape.Vertices.Max(v => v.X) - rim.Shape.Vertices.Min(v => v.X);
        Assert.InRange(spanX, wheel.Diameter - 0.02f, wheel.Diameter + 0.02f);
        Assert.InRange((rim.Shape.Vertices.Max(v => v.X) + rim.Shape.Vertices.Min(v => v.X)) / 2f,
                       wheel.Hub.X - 0.015f, wheel.Hub.X + 0.015f);
        Assert.InRange((rim.Shape.Vertices.Max(v => v.Y) + rim.Shape.Vertices.Min(v => v.Y)) / 2f,
                       wheel.Hub.Y - 0.015f, wheel.Hub.Y + 0.015f);
        Assert.InRange((rim.Shape.Vertices.Max(v => v.Z) + rim.Shape.Vertices.Min(v => v.Z)) / 2f,
                       wheel.Hub.Z - 0.015f, wheel.Hub.Z + 0.015f);
        Assert.Equal(MeasuredBody.Slot.Dash, Assert.Single(pieces, p => p.Kind == BodyParts.Kind.SteeringSpoke).Slot);
        Assert.Equal(MeasuredBody.Slot.Dash, Assert.Single(pieces, p => p.Kind == BodyParts.Kind.SteeringColumn).Slot);
        var hub = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.SteeringHub);
        float hubW = hub.Shape.Vertices.Max(v => v.X) - hub.Shape.Vertices.Min(v => v.X);
        if (wheel.AirbagPad) Assert.True(hubW > 0.13f, $"{preset}/{choice}: airbag pad is too small ({hubW:F3})");
        else Assert.True(hubW < 0.13f, $"{preset}/{choice}: horn hub is too large ({hubW:F3})");

        var glass = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.RearViewGlass);
        Assert.Equal(MeasuredBody.Slot.MirrorGlass, glass.Slot);
        Assert.Equal(0f, glass.Shape.Vertices.Average(v => v.X), 3);
        float ez = space.WindscreenTopZ - 0.035f;
        float ey = space.CeilingAt(0f, ez) - space.Spec.Mirror.Drop;
        Assert.InRange(glass.Shape.Vertices.Average(v => v.Y), ey - 0.03f, ey + 0.03f);
        Assert.InRange(glass.Shape.Vertices.Average(v => v.Z), ez - 0.01f, ez + 0.01f);
        float frontZ = glass.Shape.Vertices.Min(v => v.Z);
        float area = 0f, facingBack = 0f;
        for (int t = 0; t < glass.Shape.TriangleCount; t++)
        {
            var a = glass.Shape.Vertices[glass.Shape.Indices[t * 3]];
            var b = glass.Shape.Vertices[glass.Shape.Indices[t * 3 + 1]];
            var c = glass.Shape.Vertices[glass.Shape.Indices[t * 3 + 2]];
            if (MathF.Max(a.Z, MathF.Max(b.Z, c.Z)) > frontZ + 0.005f) continue;
            var n = Vector3.Cross(b - a, c - a);
            float mag = n.Length() / 2f;
            area += mag;
            facingBack += Vector3.Dot(n, Vector3.UnitZ) / 2f;
        }
        Assert.True(area > 0f && facingBack < -0.6f * area,
                    $"{preset}/{choice}: mirror glass does not face the cabin");
        var housing = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.RearViewMirror);
        Assert.Equal(MeasuredBody.Slot.Trim, housing.Slot);
        Assert.True(housing.Shape.Vertices.Max(v => v.X) - housing.Shape.Vertices.Min(v => v.X) > 0.12f);
        Assert.Equal(MeasuredBody.Slot.Trim, Assert.Single(pieces, p => p.Kind == BodyParts.Kind.RearViewStem).Slot);
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_cabin_has_carpet_a_headliner_and_a_parcel_shelf_where_listed(string preset, string choice)
    {
        var (body, fit) = Build(preset, choice);
        var outline = MeasuredBody.Bodies[choice];
        if (outline.FitHeight && fit.Height > 0f) outline = outline.Scaled(fit.Height / outline.Height);
        var space = BodyParts.SpaceOf(outline, fit);
        var pieces = body.PartPieces;
        if (space == null)
        {
            Assert.DoesNotContain(pieces, p => p.Kind is BodyParts.Kind.Carpet or BodyParts.Kind.Headliner or BodyParts.Kind.ParcelShelf);
            return;
        }
        var rows = BodyParts.RowLayouts(space);
        var carpet = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.Carpet);
        Assert.Equal(MeasuredBody.Slot.Carpet, carpet.Slot);
        Assert.True(carpet.Shape.Vertices.Max(v => v.Z) >= space.WindscreenFootZ - 0.10f,
                    $"{preset}/{choice}: carpet does not reach the firewall");
        var front = rows.First(r => r.Front);
        float back = (rows.FirstOrDefault(r => !r.Front)?.Z ?? front.Z) - 0.25f;
        Assert.True(carpet.Shape.Vertices.Min(v => v.Z) <= back,
                    $"{preset}/{choice}: carpet stops short of the cabin back");
        Assert.All(carpet.Shape.Vertices, v =>
            Assert.InRange(v.Y - space.FloorAt(v.Z), 0.005f, 0.06f));

        var headliner = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.Headliner);
        Assert.Equal(MeasuredBody.Slot.Headliner, headliner.Slot);
        Assert.All(headliner.Shape.Vertices, v =>
        {
            float ceil = space.CeilingAt(v.X, v.Z);
            Assert.InRange(v.Y, ceil - 0.02f, ceil + 0.002f);
        });
        Assert.True(headliner.Shape.Vertices.Max(v => v.Z) >= space.WindscreenTopZ - 0.08f,
                    $"{preset}/{choice}: headliner does not reach the windscreen top");
        Assert.True(headliner.Shape.Vertices.Min(v => v.Z) <= space.RoofRearZ + 0.10f,
                    $"{preset}/{choice}: headliner does not reach the rear window top");
        float hArea = 0f, hDown = 0f;
        for (int t = 0; t < headliner.Shape.TriangleCount; t++)
        {
            var a = headliner.Shape.Vertices[headliner.Shape.Indices[t * 3]];
            var b = headliner.Shape.Vertices[headliner.Shape.Indices[t * 3 + 1]];
            var c = headliner.Shape.Vertices[headliner.Shape.Indices[t * 3 + 2]];
            var n = Vector3.Cross(b - a, c - a);
            hArea += n.Length() / 2f;
            hDown += -n.Y / 2f;
        }
        Assert.True(hDown > 0.8f * hArea, $"{preset}/{choice}: headliner does not face down into the cabin");

        bool wantShelf = space.Spec.ParcelShelf && rows.Any(r => !r.Front);
        if (!wantShelf)
        {
            Assert.DoesNotContain(pieces, p => p.Kind == BodyParts.Kind.ParcelShelf);
            return;
        }
        var shelf = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.ParcelShelf);
        Assert.Equal(MeasuredBody.Slot.Carpet, shelf.Slot);
        var rear = rows.First(r => !r.Front);
        Assert.InRange(shelf.Shape.Vertices.Average(v => v.Z), space.CabinRearZ, rear.Z);
        Assert.True(shelf.Shape.Vertices.Average(v => v.Y) > rear.CushionTop + 0.05f,
                    $"{preset}/{choice}: parcel shelf is below the rear seat back");
        Assert.True(shelf.Shape.Vertices.Max(v => v.Y) <= space.CeilingAt(0f, shelf.Shape.Vertices.Average(v => v.Z)) + 0.001f);
    }

    private static string CoatOf(MeasuredBody.Built body, MeasuredBody.Slot slot)
        => body.Coats.First(c => (c.Surfaces & (1u << (int)slot)) != 0).Paint.Name;
}
