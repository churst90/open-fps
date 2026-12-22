using System.Numerics;
using System.Runtime.CompilerServices;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Environment;
using OpenFPS.Materials;
using OpenFPS.Server.Systems;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The five car bodies imported from CC BY 4.0 models (docs/GRAPHICS.md, stage 6, imported bodies): what the bake left
/// in Vehicles.bin.br is each car's size, within its wheels and arches, small enough, painted, and without a maker's
/// mark; the vehicles that name them find them, and a picture of each shows its paint, its ground and its wheels.
/// </summary>
public class ImportedBodyTests
{
    // Each baked car's figures as the real car is published (length, width without mirrors, height, wheelbase, m) and the
    // presets that wear it. The figures are tools/vehicles/bake.py's own, each with its published source; they are the real cars' as best known, not
    // the model's, so a model that were scaled wrongly would fail here.
    private static readonly Dictionary<string, (float Length, float Width, float Height, float Wheelbase, string[] Presets)> Cars = new()
    {
        ["hellcat"] = (5.084f, 1.989f, 1.485f, 3.048f, new[] { "v8_blown", "v8_bigcam" }),
        ["cadillac"] = (5.613f, 1.941f, 1.440f, 3.086f, new[] { "i6", "v6" }),
        ["ramvan"] = (4.468f, 1.765f, 1.636f, 2.847f, new[] { "step_van" }),
        ["sports"] = (4.493f, 1.877f, 1.234f, 2.710f, new[] { "v8_sports", "v10", "v12" }),
        ["compact"] = (4.646f, 1.799f, 1.416f, 2.700f, new[] { "i4_compact", "i4_midsize" }),
        // The second batch (Comrade1280's pack): the published car each is scaled to, as tools/vehicles/bake.py names it.
        ["pack_sedan"] = (4.620f, 1.775f, 1.460f, 2.700f, new[] { "i6_street", "boxer4_street" }),
        ["pack_hatchback"] = (4.255f, 1.799f, 1.452f, 2.637f, new[] { "i4_economy", "i4_turbo" }),
        // The Trueno (Raain86, CC BY 4.0): the 4A-GE hatchback for the two sport fours.
        ["ae86"] = (4.215f, 1.625f, 1.335f, 2.400f, new[] { "i4_sport", "i4_sport_street" }),
        ["pack_wagon"] = (4.562f, 1.799f, 1.481f, 2.635f, new[] { "boxer4" }),
        ["pack_pickup"] = (5.392f, 1.910f, 1.793f, 3.236f, new[] { "diesel_i4", "diesel_cummins", "cummins_compound", "diesel_cummins_na", "pickup_v8", "pickup_v8_flowmaster" }),
        ["pack_coupe"] = (4.780f, 1.880f, 1.410f, 2.720f, new[] { "v8_muscle", "v8_open_headers", "v8_glasspack", "v8_mild" }),
        ["pack_sport"] = (4.293f, 1.996f, 1.120f, 2.660f, new[] { "v8_flatplane", "w16" }),
    };

    public static TheoryData<string> Names => new(Cars.Keys);
    public static TheoryData<string> Presets => new(Cars.Values.SelectMany(c => c.Presets));

    // Words a maker's mark is made of: a name, a model's, a badge, a plate. The bake's list (tools/vehicles/bake.py, MAKER).
    private static readonly string[] Marks =
    {
        "dodge", "chrysler", "ram", "srt", "hellcat", "redeye", "charger", "plymouth", "cadillac", "deville", "fleetwood",
        "chevrolet", "chevy", "corvette", "stingray", "honda", "civic", "scorpion", "logo", "badge", "emblem", "plate",
        "decal", "sticker", "toyota", "trueno", "levin", "ae86", "nissan",
    };

    private static string Repo([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;

    [Fact]
    public void Every_car_the_bake_names_is_in_the_file_and_no_other()
        => Assert.Equal(Cars.Keys.Order(), ImportedBodies.Names.Order());

    [Theory, MemberData(nameof(Names))]
    public void A_car_is_within_five_per_cent_of_the_real_cars_figures(string name)
    {
        var car = ImportedBodies.Of(name)!;
        var (length, width, height, wheelbase, _) = Cars[name];
        Assert.InRange(car.Length, length * 0.93f, length * 1.05f);
        // Wider tolerance: the widebody flares are not in the published width. The mirrors are not in either.
        Assert.InRange(car.Width, width * 0.93f, width * 1.10f);
        // The pack's bodies are low-poly and stylised: the saloon and the estate stand 5 and 7 per cent under the real cars.
        Assert.InRange(car.Height, height * 0.92f, height * 1.05f);
        Assert.InRange(car.FrontZ - car.RearZ, wheelbase * 0.95f, wheelbase * 1.05f);
    }

    [Theory, MemberData(nameof(Names))]
    public void A_car_is_small_enough_and_has_paint_and_glass(string name)
    {
        var car = ImportedBodies.Of(name)!;
        Assert.InRange(car.Indices.Length / 3, 1, 40000);
        Assert.True(car.Positions.Length <= 65536, "a triangle's index is 16 bits");
        int Count(MeasuredBody.Slot s) => car.Slots.Count(x => x == (byte)s);
        // The slots' paint: what the vehicle's id picks the colour of.
        Assert.True(Count(MeasuredBody.Slot.Panel) > 0, "no panel");
        Assert.True(Count(MeasuredBody.Slot.Glass) > 0, "no glass");
        Assert.True(Count(MeasuredBody.Slot.Panel) + Count(MeasuredBody.Slot.Door) + Count(MeasuredBody.Slot.Roof) > car.Slots.Length / 3,
                    "under a third of it is paint");
        Assert.All(car.Slots, s => Assert.InRange(s, (byte)0, (byte)(Enum.GetValues<MeasuredBody.Slot>().Length - 1)));
        Assert.All(car.Indices, i => Assert.InRange(i, 0, car.Positions.Length - 1));
        Assert.All(car.Normals, n => Assert.InRange(n.Length(), 0.9f, 1.1f));
    }

    // Every model has its own mirrors but the Cadillac's, made without them, and the pack's sports car, whose mirrors
    // stand inside the width of its flared arches and so were never apart from its body.
    public static TheoryData<string> Mirrored => new(Cars.Keys.Where(n => n is not ("cadillac" or "pack_sport")));

    [Fact]
    public void The_trueno_parks_with_its_pop_ups_down_and_raises_them_only_when_lit()
    {
        var car = ImportedBodies.Of("ae86")!;
        // The model's pods stood open; closed, nothing over the lamp holes stands above the bonnet's crown inboard of them.
        float Top(float inner, float outer)
        {
            float top = 0f;
            for (int t = 0; t < car.Slots.Length; t++)
            {
                if (car.Slots[t] != (byte)MeasuredBody.Slot.Panel) continue;
                for (int k = 0; k < 3; k++)
                {
                    var p = car.Positions[car.Indices[3 * t + k]];
                    if (MathF.Abs(p.X) > inner && MathF.Abs(p.X) < outer && p.Z > 1.85f) top = MathF.Max(top, p.Y);
                }
            }
            return top;
        }
        float crown = Top(0.20f, 0.34f), pods = Top(0.40f, 0.60f);
        Assert.True(pods < crown + 0.01f, $"the pods stand {pods} m up against the bonnet's {crown}");
        var heads = car.Lamps.Where(l => l.Kind == 0).ToList();
        Assert.Equal(2, heads.Count);
        Assert.All(heads, l => Assert.InRange(l.Raised, 0.01f, 0.12f));
        foreach (var other in ImportedBodies.Names.Where(n => n != "ae86"))
            Assert.All(ImportedBodies.Of(other)!.Lamps, l => Assert.Equal(0f, l.Raised));
    }

    [Theory, MemberData(nameof(Mirrored))]
    public void A_cars_own_mirrors_are_kept_past_its_width_with_their_glass(string name)
    {
        var car = ImportedBodies.Of(name)!;
        foreach (float side in new[] { -1f, 1f })
        {
            var glass = new List<Vector3>();
            for (int t = 0; t < car.Slots.Length; t++)
                if (car.Slots[t] == (byte)MeasuredBody.Slot.MirrorGlass)
                    glass.Add((car.Positions[car.Indices[3 * t]] + car.Positions[car.Indices[3 * t + 1]] + car.Positions[car.Indices[3 * t + 2]]) / 3f);
            glass.RemoveAll(m => MathF.Sign(m.X) != side);
            Assert.True(glass.Count > 0, $"no mirror glass on the {(side < 0 ? "left" : "right")}");
            // A mirror stands out past the width the car is measured at, above the wheels and between the axles.
            float reach = 0f;
            for (int t = 0; t < car.Slots.Length; t++)
                if (car.Slots[t] == (byte)MeasuredBody.Slot.MirrorGlass)
                    for (int k = 0; k < 3; k++) reach = MathF.Max(reach, side * car.Positions[car.Indices[3 * t + k]].X);
            Assert.True(reach > car.Width / 2f, $"the mirror is inside the width, {reach} m against {car.Width / 2f}");
            Assert.All(glass, m => Assert.InRange(m.Y, car.HubY + car.TyreRadius, car.Height));
            Assert.All(glass, m => Assert.InRange(m.Z, car.RearZ, car.FrontZ));
        }
    }

    [Theory, MemberData(nameof(Names))]
    public void A_cars_wheels_sit_in_its_arches_and_no_body_is_inside_a_tyre(string name)
    {
        var car = ImportedBodies.Of(name)!;
        // The tyres stand inside the body's length and width, and under its roof.
        Assert.InRange(car.FrontZ, -car.Length / 2f, car.Length / 2f);
        Assert.InRange(car.RearZ, -car.Length / 2f, car.Length / 2f);
        Assert.InRange(car.Track / 2f + car.TyreWidth / 2f, 0f, car.Width / 2f + 0.05f);
        Assert.InRange(car.HubY + car.TyreRadius, 0f, car.Height);
        Assert.InRange(car.HubY, car.TyreRadius - 0.03f, car.TyreRadius + 0.03f);
        // An arch is empty round its tyre: no triangle of the body's has its middle in a tyre's cylinder.
        var tyres = new List<(float X, float Z)>();
        foreach (float z in new[] { car.FrontZ, car.RearZ })
            foreach (float side in new[] { -1f, 1f }) tyres.Add((side * car.Track / 2f, z));
        for (int t = 0; t < car.Indices.Length; t += 3)
        {
            var middle = (car.Positions[car.Indices[t]] + car.Positions[car.Indices[t + 1]] + car.Positions[car.Indices[t + 2]]) / 3f;
            foreach (var (x, z) in tyres)
            {
                float radial = MathF.Sqrt((middle.Y - car.HubY) * (middle.Y - car.HubY) + (middle.Z - z) * (middle.Z - z));
                Assert.False(radial < car.TyreRadius * 0.95f && MathF.Abs(middle.X - x) < car.TyreWidth / 2f * 0.95f,
                             $"{name}: a triangle at {middle} is inside the tyre at x {x}, z {z}");
            }
        }
    }

    [Theory, MemberData(nameof(Names))]
    public void No_name_that_is_kept_is_a_makers_mark(string name)
    {
        var kept = File.ReadAllLines(Path.Combine(Repo(), "tools", "vehicles", "kept_names.tsv"))
                       .Select(l => l.Split('\t')).Where(f => f[0] == name).Select(f => f[1]).ToList();
        Assert.NotEmpty(kept);
        foreach (string n in kept)
        {
            // Words are runs of letters, and a capital after a small letter starts another ("BadgeLogo").
            var words = System.Text.RegularExpressions.Regex.Matches(
                    System.Text.RegularExpressions.Regex.Replace(n, "([a-z])([A-Z])", "$1 $2"), "[A-Za-z]+")
                .Select(m => m.Value.ToLowerInvariant());
            Assert.Empty(words.Intersect(Marks));
        }
    }

    [Theory, MemberData(nameof(Presets))]
    public void A_vehicle_that_names_an_imported_body_finds_it(string preset)
    {
        Assert.True(MeasuredBody.Has(preset));
        Assert.True(MeasuredBody.IsImported(preset));
        var car = Cars.First(c => c.Value.Presets.Contains(preset));
        var (built, fit) = Build(preset);
        Assert.NotNull(built.Ready);
        // The fit takes out only what is inside the game's tyres.
        int baked = ImportedBodies.Of(car.Key)!.Indices.Length / 3;
        Assert.InRange(built.Mesh.TriangleCount, baked - 400, baked);
        // The body is its vehicle's length, width and height.
        Assert.Equal(fit.Length, built.Mesh.BoundsMax.Z - built.Mesh.BoundsMin.Z, 1);
        Assert.InRange(built.Mesh.BoundsMax.Y, fit.Height * 0.98f, fit.Height * 1.02f);
        Assert.NotEmpty(built.Fittings.Lamps);
        Assert.Contains(built.Fittings.Lamps, l => l.Kind == CarFittings.LampKind.Head);
        Assert.Contains(built.Fittings.Lamps, l => l.Kind == CarFittings.LampKind.Tail);
        // Every other vehicle keeps the body it had: a built outline, with no baked mesh.
        Assert.NotNull(MeasuredBody.StandIn(preset, fit, "Steel"));
        Assert.Null(MeasuredBody.StandIn(preset, fit, "Steel")!.Ready);
    }

    [Fact]
    public void Only_the_listed_presets_name_an_imported_body()
        => Assert.Equal(Cars.Values.SelectMany(c => c.Presets).Order(), MeasuredBody.Presets.Where(MeasuredBody.IsImported).Order());

    [Theory, MemberData(nameof(Presets))]
    public void The_games_wheels_stand_in_the_fitted_arches(string preset)
    {
        var (built, _) = Build(preset);
        var vehicle = MachineRegistry.VehicleFor(preset);
        var mesh = built.Mesh;
        // Where the game draws a wheel (the physics' own), no triangle of the body has its middle.
        foreach (var w in VehicleWheels.Of(vehicle))
            for (int t = 0; t < mesh.Indices.Length; t += 3)
            {
                var m = (mesh.Vertices[mesh.Indices[t]] + mesh.Vertices[mesh.Indices[t + 1]] + mesh.Vertices[mesh.Indices[t + 2]]) / 3f;
                float radial = MathF.Sqrt((m.Y - w.Y) * (m.Y - w.Y) + (m.Z - w.Z) * (m.Z - w.Z));
                Assert.False(radial < w.Radius * 0.95f && MathF.Abs(m.X - w.X) < w.Width / 2f * 0.95f,
                             $"{preset}: a triangle at {m} is inside the wheel at x {w.X}, z {w.Z}");
            }
    }

    [Theory, MemberData(nameof(Presets))]
    public void Every_imported_cabin_fills_its_measured_room_inside_the_skin_with_seats_wheel_dash_mirror_and_trim(string preset)
    {
        var (built, fit) = Build(preset);
        var body = MeasuredBody.BodiesOf(preset).Single(b => MeasuredBody.IsImported(preset, b));
        var parts = built.PartPieces.Where(p => BodyParts.IsCabin(p.Kind)).ToList();
        if (!MeasuredBody.CabinOfImported.TryGetValue(body, out var ic) || ic is null)
        {
            Assert.Empty(parts);
            return;
        }
        var carName = MeasuredBody.ImportedCarOf(body) ?? throw new InvalidOperationException($"{body} has no imported car");
        var car = ImportedBodies.Of(carName) ?? throw new InvalidOperationException($"{carName} is not in Vehicles.bin.br");
        var fitted = ImportedBodies.Fit(car, fit);
        var outline = ImportedBodies.CabinOutline(car, fitted, fit, ic.Cabin, ic.Year, ic.Rhd);
        var space = BodyParts.SpaceOf(outline, fit)!;
        Assert.NotNull(space);
        Assert.InRange(parts.Sum(p => p.Shape.TriangleCount), 100, 2999);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.SeatCushion);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.SeatBack);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.Dashboard);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.Console);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.SteeringWheel);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.RearViewGlass);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.Carpet);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.Headliner);

        var rows = BodyParts.RowLayouts(space);
        var front = rows.First(r => r.Front);
        Assert.Contains(parts, p => p.Kind == BodyParts.Kind.DoorCard);
        var wheel = BodyParts.DriverWheel(space, front);
        int driverSign = ic.Rhd ? 1 : -1;
        Assert.True(wheel.DriverX * driverSign > 0.05f, $"{preset}: wheel is on the wrong side");
        Assert.True(wheel.Hub.Z > front.Z, $"{preset}: wheel is not in front of the driver's seat");
        Assert.True(rows.All(r => r.Headroom >= 0.55f),
                    $"{preset}: head room {rows.Min(r => r.Headroom):F3} m is too small");
        foreach (var row in rows)
        {
            Assert.True(row.Z < space.WindscreenFootZ - 0.10f);
            Assert.InRange(row.Z, fit.Rear.Z + 0.02f, fit.Front.Z - 0.02f);
            Assert.True(row.Z - 0.13f >= fit.Rear.Z && row.Z + row.Row.CushionLength - 0.13f <= fit.Front.Z,
                        $"{preset}: {(row.Front ? "front" : "rear")} cushion is outside the axles");
        }
        foreach (var piece in parts.Where(p => p.Kind is BodyParts.Kind.SeatCushion or BodyParts.Kind.SeatRunner))
            foreach (var v in piece.Shape.Vertices)
            {
                Assert.InRange(v.Z, fit.Rear.Z - 1e-3f, fit.Front.Z + 1e-3f);
                Assert.True(v.Z < space.WindscreenFootZ);
                Assert.True(v.Y <= space.CeilingAt(v.X, v.Z) + 1e-3f);
            }
        Assert.True(parts.Where(p => p.Kind == BodyParts.Kind.Dashboard).All(p => p.Shape.Vertices.Max(v => v.Z) <= space.WindscreenFootZ + 0.02f));
        var glass = parts.Single(p => p.Kind == BodyParts.Kind.RearViewGlass);
        var glassCentre = glass.Shape.Vertices.Aggregate(Vector3.Zero, (sum, v) => sum + v) / glass.Shape.Vertices.Length;
        Assert.InRange(glassCentre.X, -0.015f, 0.015f);
        Assert.InRange(glassCentre.Z, space.WindscreenTopZ - 0.18f, space.WindscreenTopZ + 0.03f);

        float across = fit.Width / outline.Width;
        foreach (var piece in parts)
        {
            for (int t = 0; t < piece.Shape.TriangleCount; t++)
            {
                var a = piece.Shape.Vertices[piece.Shape.Indices[3 * t]];
                var b = piece.Shape.Vertices[piece.Shape.Indices[3 * t + 1]];
                var c = piece.Shape.Vertices[piece.Shape.Indices[3 * t + 2]];
                Assert.True(Vector3.Dot(Vector3.Normalize(Vector3.Cross(b - a, c - a)), piece.Outward[t]) > 0f,
                            $"{preset}: {piece.Kind} has an inward-wound face");
            }
            foreach (var v in piece.Shape.Vertices)
            {
                Assert.True(v.Y > space.FloorAt(v.Z) + 0.002f,
                            $"{preset}: {piece.Kind} at {v} is below the floor {space.FloorAt(v.Z):F3}");
                var right = MeasuredBody.RightHalf(outline, BodyParts.SOfZ(outline, fit, v.Z), v.Z, fit, across);
                Assert.True(InsidePoly(right, MathF.Abs(v.X), v.Y),
                            $"{preset}: {piece.Kind} at {v} is outside the fitted skin (s {BodyParts.SOfZ(outline, fit, v.Z):F2}, side {space.SideAt(v.Z, v.Y):F3}, floor {space.FloorAt(v.Z):F3}, ceil {space.CeilingAt(MathF.Abs(v.X), v.Z):F3}, belt {MeasuredBody.At(outline.Belt, BodyParts.SOfZ(outline, fit, v.Z)):F3}, top {MeasuredBody.At(outline.Top, BodyParts.SOfZ(outline, fit, v.Z)):F3})");
                Assert.InRange(v.Z, -fit.Length / 2f - 0.01f, fit.Length / 2f + 0.01f);
            }
        }

        var slots = new[]
        {
            MeasuredBody.Slot.Seat, MeasuredBody.Slot.Dash, MeasuredBody.Slot.Carpet,
            MeasuredBody.Slot.Headliner, MeasuredBody.Slot.Wheel,
        };
        uint bits = 0;
        foreach (var slot in slots)
        {
            bits |= 1u << (int)slot;
            Assert.DoesNotContain(slot, MeasuredBody.LiverySlots);
        }
        Assert.Equal(0u, built.PopularSlots & bits);
        var trim = MeasuredBody.CabinTrimFor(preset, body, 0);
        foreach (var slot in slots)
        {
            var coat = Assert.Single(built.Coats, c => (c.Surfaces & (1u << (int)slot)) != 0);
            Assert.NotNull(coat.Paint.Surface);
            Assert.True(SurfaceSets.TryGet(coat.Paint.Surface!, out _));
            Assert.Equal(trim.Colour, coat.Paint.Color);
            Assert.Equal(coat.Paint.Surface, built.Materials[(int)slot]);
        }
        var trimAgain = MeasuredBody.CabinTrimFor(preset, body, 0);
        Assert.Equal(trim.Key, trimAgain.Key);
        Assert.Equal(trim.Colour, trimAgain.Colour);
        var geometry = MeasuredBody.GeometryFor(preset, body, fit,
            MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        Assert.NotNull(geometry);
        var trimmed = MeasuredBody.WithCabinTrim(geometry, preset, body, 0);
        Assert.Same(geometry.Mesh, trimmed.Mesh);
        Assert.Equal(trim.Colour, Assert.Single(trimmed.Coats,
            c => (c.Surfaces & (1u << (int)MeasuredBody.Slot.Seat)) != 0).Paint.Color);
        if (body == "ae86_hatch") Assert.True(wheel.DriverX > 0f, "the Trueno is right-hand drive");
        else Assert.True(wheel.DriverX < 0f, $"{preset}: imported cars are left-hand drive");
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

    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit) Build(string preset)
    {
        var vehicle = MachineRegistry.VehicleFor(preset);
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle));
        Assert.NotNull(fit);
        var built = MeasuredBody.For(preset, fit.Value, MachineRegistry.Shell(preset).MaterialOf(BodyFace.Panel));
        Assert.NotNull(built);
        return (built, fit.Value);
    }

    // ---- Pictures ----

    private const int W = 640, H = 400;

    // A preset to draw each car with, and the paint its id picks (Paints.Of) is whatever it is: the checks name no colour.
    private static readonly Dictionary<string, string> Drawn = new()
    {
        ["hellcat"] = "v8_blown", ["cadillac"] = "i6", ["ramvan"] = "step_van", ["sports"] = "v10", ["compact"] = "i4_compact",
        ["pack_sedan"] = "i6_street", ["pack_hatchback"] = "i4_economy", ["ae86"] = "i4_sport", ["pack_wagon"] = "boxer4", ["pack_pickup"] = "pickup_v8",
        ["pack_coupe"] = "v8_muscle", ["pack_sport"] = "w16",
    };

    /// <summary>
    /// Each car on a concrete lot at noon, seen from its side and from its front three-quarter: the ground is lit and
    /// not black or white, the flank is not the ground's colour, and the tyre is dark where the vehicle's wheel stands.
    /// The pictures are kept (OPENFPS_GRAPHICS_OUT) as imported-NAME-VIEW.png.
    /// </summary>
    [GraphicsFact] public void The_hellcat_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("hellcat");
    [GraphicsFact] public void The_cadillac_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("cadillac");
    [GraphicsFact] public void The_van_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("ramvan");
    [GraphicsFact] public void The_sports_car_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("sports");
    [GraphicsFact] public void The_compact_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("compact");
    [GraphicsFact] public void The_saloon_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("pack_sedan");
    [GraphicsFact] public void The_hatchback_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("pack_hatchback");
    [GraphicsFact] public void The_trueno_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("ae86");
    [GraphicsFact] public void The_estate_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("pack_wagon");
    [GraphicsFact] public void The_pickup_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("pack_pickup");
    [GraphicsFact] public void The_coupe_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("pack_coupe");
    [GraphicsFact] public void The_pack_sports_car_is_drawn_with_its_paint_its_ground_and_its_wheels() => Draw("pack_sport");

    private static void Draw(string name)
    {
        foreach (string view in new[] { "side", "three-quarter" }) Draw(name, view);
    }

    private static void Draw(string name, string view)
    {
        string preset = Drawn[name];
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { ForcedBodies = Wearing(preset, 9) };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Car(9, "engine:" + preset));
        var vehicle = MachineRegistry.VehicleFor(preset);
        var wheels = VehicleWheels.Of(vehicle);
        var eye = view == "side" ? new Vector3(8f, 1.1f, 0f) : new Vector3(5.2f, 1.7f, 6.5f);
        var target = new Vector3(0f, 0.7f, 0f);
        var world = new TriangleWorldBuilder(250f).Build(new[] { Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Concrete") },
                                                         Array.Empty<SolidSpec>());
        // The body is made on another thread; the picture is taken when it is.
        IReadOnlyList<WorldPicture.Body> bodies;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while ((bodies = graphics.BodiesOf(snap, -1, eye, 100.0, new List<CarLights.Light>()))[0].Ready == null)
        {
            Assert.True(clock.Elapsed.TotalSeconds < 60, "the imported body was not made in a minute");
            Thread.Sleep(20);
        }
        byte[]? rgba = Renderer.Picture(W, H, scene =>
        {
            var picture = new WorldPicture { Runner = work => work() };
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(12f, 80));
            picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep($"imported-{name}-{view}", rgba!, W, H);

        // The ground, in front of the car at the bottom of the picture, is lit concrete, neither black nor white.
        var ground = Pixel(rgba!, W / 2, H - 12);
        Assert.InRange(Luma(ground), 30f, 235f);
        // The flank, at the sill, is not the ground.
        var fit = VehicleWheels.BodyFitOf(vehicle, wheels)!.Value;
        var flank = Pixel(rgba!, Project(new Vector3(fit.Width / 2f - 0.02f, 0.62f, -0.2f), eye, target, W, H));
        Assert.True(Vector3.Distance(flank, ground) > 12f, $"{name} {view}: the flank {flank} is the ground's {ground}");
        // Each wheel on the near side is dark at its tread's lower rear, in the arch's shade.
        foreach (var w in wheels.Where(w => w.X > 0f))
        {
            var tyre = Pixel(rgba!, Project(new Vector3(w.X + w.Width / 2f, w.Y - w.Radius * 0.8f, w.Z), eye, target, W, H));
            Assert.True(Luma(tyre) < 90f, $"{name} {view}: the tyre at z {w.Z} is {tyre}");
        }
    }

    // ---- Paint and lamps across the cars ----

    // Entity ids Paints.Of gives a light paint (solid white), a dark one (solid black) and a colour (red); the test
    // below checks they still do, so a change to the table cannot leave the pictures drawn in other paints.
    private static readonly (int Id, string Paint, string Tag)[] Paintings =
    {
        (3, "solid white", "light"), (1, "solid black", "dark"), (23, "red", "colour"),
    };

    [Fact]
    public void The_ids_the_pictures_use_give_a_light_a_dark_and_a_colour_paint()
        => Assert.All(Paintings, p => Assert.Equal(p.Paint, Paints.Of(p.Id).Name));

    // A preset chooses among several bodies by the vehicle's id, so the pictures force its imported one, as the lab's park= does.
    private static Dictionary<int, string> Wearing(string preset, int id)
        => new() { [id] = MeasuredBody.BodiesOf(preset).Single(b => MeasuredBody.IsImported(preset, b)) };

    /// <summary>One picture of <paramref name="preset"/> as entity <paramref name="id"/> on a lot, by day or at night with
    /// its lamps on (CarLightsTests' patrol car: light at 0 hours, exposure 4, no glare).</summary>
    internal static byte[] Photo(string preset, int id, Vector3 eye, Vector3 target, bool night, string keep, int w = 800, int h = 500)
    {
        var graphics = new ClientGraphicsSystem(new LocalPlayerState()) { LampsOn = night, ForcedBodies = Wearing(preset, id) };
        var snap = new WorldSnapshot();
        snap.DynamicEntities.Add(Car(id, "engine:" + preset));
        var world = new TriangleWorldBuilder(250f).Build(new[] { Box(1, new Vector3(0f, -0.05f, 0f), new Vector3(60f, 0.1f, 60f), "Concrete") },
                                                         Array.Empty<SolidSpec>());
        IReadOnlyList<WorldPicture.Body> bodies;
        var lights = new List<CarLights.Light>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while ((bodies = graphics.BodiesOf(snap, -1, eye, 100.0, lights))[0].Ready == null)
        {
            Assert.True(clock.Elapsed.TotalSeconds < 60, "the imported body was not made in a minute");
            Thread.Sleep(20);
            lights.Clear();
        }
        byte[]? rgba = Renderer.Picture((uint)w, (uint)h, scene =>
        {
            var picture = new WorldPicture { Runner = work => work() };
            ClientGraphicsSystem.Build(scene, ClientGraphicsSystem.LightAt(night ? 0f : 12f, 80));
            picture.Update(scene, world, bodies, budgetMs: double.MaxValue);
            if (night) ClientGraphicsSystem.DrawCarLights(scene, lights, new Dictionary<long, int>());
            ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, Vector3.Normalize(target - eye)));
            if (night)
            {
                scene.ExposureEv100(4f);
                scene.Glare(false);
            }
        }, out string error);
        Assert.True(rgba != null, error);
        GraphicsForTests.Keep(keep, rgba!, w, h);
        return rgba!;
    }

    private static readonly Vector3 DayEye = new(4.0f, 1.5f, 5.0f), RearEye = new(4.0f, 1.5f, -5.0f), LookAt = new(0f, 0.6f, 0f);

    /// <summary>Every car by day in three paints and at night from the front and the back: only pictures, kept for looking.</summary>
    [GraphicsFact]
    public void Every_car_is_photographed_by_day_in_three_paints_and_at_night()
    {
        foreach (var (name, preset) in Drawn)
        {
            foreach (var (id, _, tag) in Paintings) Photo(preset, id, DayEye, LookAt, false, $"imported-{name}-day-{tag}");
            Photo(preset, 9, DayEye, LookAt, true, $"imported-{name}-night-front");
            Photo(preset, 9, RearEye, LookAt, true, $"imported-{name}-night-rear");
        }
    }

    // ---- Rims by era ----

    // The kinds each car's rims come from: the C7 the supercar set, the modern saloons their own alloys, the 1980s
    // saloon wire wheels, full hubcaps and a few alloys, and the van keeps steel.
    private static readonly Dictionary<string, RimKind[]> RimKinds = new()
    {
        ["v8_blown"] = new[] { RimKind.Split5, RimKind.Spoke10, RimKind.Alloy },
        ["v8_bigcam"] = new[] { RimKind.Split5, RimKind.Spoke10, RimKind.Alloy },
        ["v8_sports"] = new[] { RimKind.Mesh, RimKind.Split5, RimKind.Spoke10 },
        ["v10"] = new[] { RimKind.Mesh, RimKind.Split5, RimKind.Spoke10 },
        ["v12"] = new[] { RimKind.Mesh, RimKind.Split5, RimKind.Spoke10 },
        ["i4_compact"] = new[] { RimKind.Alloy, RimKind.Spoke10, RimKind.Split5 },
        ["i4_midsize"] = new[] { RimKind.Alloy, RimKind.Spoke10, RimKind.Split5 },
        ["i6"] = new[] { RimKind.Wire, RimKind.Cover, RimKind.Spoke10, RimKind.Alloy },
        ["v6"] = new[] { RimKind.Wire, RimKind.Cover, RimKind.Spoke10, RimKind.Alloy },
        // The second batch's bodies keep the rim sets their vehicles already had; a vehicle with no set (the saloon, the
        // hatchbacks and the estate) wears the game's plain wheel and is not asked for rims.
        ["v8_muscle"] = new[] { RimKind.Rally, RimKind.Mag5, RimKind.Slot5, RimKind.DogDish, RimKind.Alloy }, ["v8_open_headers"] = new[] { RimKind.Rally, RimKind.Mag5, RimKind.Slot5, RimKind.DogDish, RimKind.Alloy },
        ["v8_glasspack"] = new[] { RimKind.Rally, RimKind.Mag5, RimKind.Slot5, RimKind.DogDish, RimKind.Alloy }, ["v8_mild"] = new[] { RimKind.Rally, RimKind.Mag5, RimKind.Slot5, RimKind.DogDish, RimKind.Alloy },
        ["v8_flatplane"] = new[] { RimKind.Mesh, RimKind.Split5, RimKind.Spoke10 }, ["w16"] = new[] { RimKind.Mesh, RimKind.Split5, RimKind.Spoke10 },
        ["diesel_i4"] = new[] { RimKind.Lug8, RimKind.Alloy }, ["diesel_cummins"] = new[] { RimKind.Lug8, RimKind.Alloy },
        ["cummins_compound"] = new[] { RimKind.Lug8, RimKind.Alloy }, ["diesel_cummins_na"] = new[] { RimKind.Lug8, RimKind.Alloy },
        ["pickup_v8"] = new[] { RimKind.Lug8, RimKind.Alloy }, ["pickup_v8_flowmaster"] = new[] { RimKind.Lug8, RimKind.Alloy },
    };

    [Theory, MemberData(nameof(Presets))]
    public void A_car_wears_rims_of_its_own_era(string preset)
    {
        var (built, _) = Build(preset);
        if (preset == "step_van")
        {
            Assert.All(built.Rims ?? Array.Empty<Rim>(), r => Assert.True(r.Kind is RimKind.Disc or RimKind.Steel, $"the van wears {r.Kind}"));
            return;
        }
        if (!RimKinds.ContainsKey(preset)) return;
        Assert.NotNull(built.Rims);
        Assert.NotEmpty(built.Rims!);
        Assert.All(built.Rims!, r => Assert.Contains(r.Kind, RimKinds[preset]));
        // Not one style for every car: the set offers a choice.
        Assert.True(built.Rims!.Select(r => r.Kind).Distinct().Count() >= 2, preset);
    }

    [Fact]
    public void The_cadillacs_rims_offer_wire_wheels_and_full_hubcaps()
    {
        var kinds = Build("i6").Body.Rims!.Select(r => r.Kind).ToHashSet();
        Assert.Contains(RimKind.Wire, kinds);
        Assert.Contains(RimKind.Cover, kinds);
    }

    // ---- Lamps at night ----

    private static (int X, int Y) At(Vector3 p, Vector3 eye) => Project(p, eye, LookAt, 800, 500);

    private static Vector3 Px(byte[] rgba, (int X, int Y) at, int w = 800, int h = 500)
    {
        int i = (Math.Clamp(at.Y, 0, h - 1) * w + Math.Clamp(at.X, 0, w - 1)) * 4;
        return new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    // The best pixel (by the given measure) within 12 pixels of a point, so a lamp seen a pixel off still counts.
    private static Vector3 Brightest(byte[] rgba, (int X, int Y) at, Func<Vector3, float> by)
    {
        Vector3 best = Vector3.Zero; float top = float.MinValue;
        for (int dy = -12; dy <= 12; dy++)
            for (int dx = -12; dx <= 12; dx++)
            {
                var c = Px(rgba, (at.X + dx, at.Y + dy));
                if (by(c) > top) { top = by(c); best = c; }
            }
        return best;
    }

    /// <summary>At night every car's near head lamp is bright, its near tail lamp is red, and the roof, which has no
    /// lamp, is dark: nothing glows where the real car has no lamp.</summary>
    [GraphicsFact]
    public void At_night_head_lamps_glow_tail_lamps_are_red_and_the_roof_is_dark()
    {
        foreach (var (name, preset) in Drawn)
        {
            var (built, fit) = Build(preset);
            var front = Photo(preset, 9, DayEye, LookAt, true, $"imported-{name}-night-front");
            var rear = Photo(preset, 9, RearEye, LookAt, true, $"imported-{name}-night-rear");
            var head = built.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Head).OrderBy(l => MathF.Abs(l.At.X - DayEye.X)).First();
            var h = Brightest(front, At(head.At, DayEye), Luma);
            Assert.True(Luma(h) > 170f, $"{name}: the near head lamp is {h}");
            // Either tail lamp: the car's own body can hide the near one from this corner.
            var t = built.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Tail)
                         .Select(l => Brightest(rear, At(l.At, RearEye), c => c.X - (c.Y + c.Z) / 2f)).MaxBy(c => c.X);
            Assert.True(t.X > 40f && t.X > 3f * (t.Y + 1f) && t.X > 3f * (t.Z + 1f), $"{name}: the tail lamps are {t}; lamps at {string.Join(" ", built.Fittings.Lamps.Where(l => l.Kind == CarFittings.LampKind.Tail).Select(l => $"{l.At}->{At(l.At, RearEye)}"))}");
            // The roof's middle, a lamp-free part of the body, stays dark (the picture has no glare and no moon).
            var roof = Px(front, At(new Vector3(0f, fit.Height - 0.02f, 0f), DayEye));
            Assert.True(Luma(roof) < 60f, $"{name}: the roof glows {roof}");
        }
    }

    /// <summary>A lamp's face is no wider than a real lamp, and sits inside the car's width.</summary>
    [Theory, MemberData(nameof(Presets))]
    public void A_lamp_is_no_wider_than_a_real_one_and_inside_the_body(string preset)
    {
        var (built, fit) = Build(preset);
        Assert.All(built.Fittings.Lamps, l =>
        {
            Assert.True(l.Width <= 0.45f, $"{preset} {l.Kind}: {l.Width} m wide");
            Assert.True(MathF.Abs(l.At.X) + l.Width / 2f <= fit.Width / 2f + 0.02f, $"{preset} {l.Kind} sticks out at {l.At.X}");
        });
    }

    // ---- Paint across colours ----

    /// <summary>The same car by day in a light and a dark paint: its panels change a great deal and its tyres do not.</summary>
    [GraphicsFact]
    public void Panels_take_the_paint_and_tyres_do_not()
    {
        // The van's fleet-white livery is fixed, so it takes no id's paint.
        foreach (var (name, preset) in Drawn.Where(d => d.Key != "ramvan"))
        {
            var (built, fit) = Build(preset);
            var light = Photo(preset, Paintings[0].Id, DayEye, LookAt, false, $"imported-{name}-day-light");
            var dark = Photo(preset, Paintings[1].Id, DayEye, LookAt, false, $"imported-{name}-day-dark");
            var car = ImportedBodies.Of(name)!;
            var change = new List<float>();
            for (int t = 0; t < car.Slots.Length; t += 7)
            {
                if (car.Slots[t] != (byte)MeasuredBody.Slot.Panel) continue;
                var m = (car.Positions[car.Indices[3 * t]] + car.Positions[car.Indices[3 * t + 1]] + car.Positions[car.Indices[3 * t + 2]]) / 3f;
                var p = At(m, DayEye);
                if (p.X < 4 || p.Y < 4 || p.X > 795 || p.Y > 495) continue;
                change.Add(Luma(Px(light, p)) - Luma(Px(dark, p)));
            }
            Assert.True(change.Count > 20, $"{name}: {change.Count} panel samples");
            change.Sort();
            Assert.True(change[change.Count * 3 / 4] > 40f, $"{name}: the upper quartile of panels is only {change[change.Count * 3 / 4]} lighter in white than in black");
            foreach (var w in VehicleWheels.Of(MachineRegistry.VehicleFor(preset)).Where(w => w.X > 0f))
            {
                var spot = At(new Vector3(w.X + w.Width / 2f, w.Y - w.Radius * 0.8f, w.Z), DayEye);
                Assert.True(Luma(Px(light, spot)) < 90f, $"{name}: the tyre at z {w.Z} is {Px(light, spot)} in the white car");
                Assert.True(MathF.Abs(Luma(Px(light, spot)) - Luma(Px(dark, spot))) < 30f, $"{name}: the tyre takes the paint");
            }
        }
    }

    private static EntitySnapshot Car(int id, string sound)
    {
        var def = new EntityDefinition
        {
            EntityId = id, Type = EntityType.StaticObject,
            Collider = new ColliderComponent { Shape = ColliderShape.Box, Size = new Vector3(2f, 1.55f, 5.1f), IsSolid = false },
            Material = new MaterialComponent { Material = "Metal" },
            SoundEmitter = new SoundEmitterComponent { SoundId = sound },
        };
        return new EntitySnapshot { Id = id, Definition = def, Transform = new Transform { Position = Vector3.Zero, Rotation = Quaternion.Identity } };
    }

    private static SolidSpec Box(int owner, Vector3 centre, Vector3 size, string material)
        => SolidSpec.OfShape(owner, centre, Quaternion.Identity, size,
                             new Surface(material, new Construction(Vector3.One, new WallBuild(0f, 0f, 0)),
                                         GeometryLayers.Physical | GeometryLayers.Acoustics, SurfaceFlags.None, 0f),
                             null, AcousticRegistry.IsGlass);

    private static Vector3 Pixel(byte[] rgba, int x, int y)
    {
        int i = (Math.Clamp(y, 0, H - 1) * W + Math.Clamp(x, 0, W - 1)) * 4;
        return new Vector3(rgba[i], rgba[i + 1], rgba[i + 2]);
    }

    private static Vector3 Pixel(byte[] rgba, (int X, int Y) at) => Pixel(rgba, at.X, at.Y);

    private static float Luma(Vector3 c) => 0.2126f * c.X + 0.7152f * c.Y + 0.0722f * c.Z;

    // A point's pixel in a picture the camera of Scene.Camera took: a vertical field of view of 60 degrees, top row first.
    private static (int X, int Y) Project(Vector3 p, Vector3 eye, Vector3 target, int w, int h)
    {
        var back = Vector3.Normalize(eye - target);
        var right = Vector3.Normalize(Vector3.Cross(back, Vector3.UnitY));
        var up = Vector3.Cross(right, back);
        var d = p - eye;
        float depth = Vector3.Dot(d, -back), tan = MathF.Tan(30f * MathF.PI / 180f);
        return ((int)MathF.Round((Vector3.Dot(d, right) / (depth * (w / (float)h) * tan) * 0.5f + 0.5f) * w),
                (int)MathF.Round((0.5f - Vector3.Dot(d, up) / (depth * tan) * 0.5f) * h));
    }
}
