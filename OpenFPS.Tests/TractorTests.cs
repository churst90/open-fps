using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using OpenFPS.Sound;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// The tractor unit's own body (docs/VEHICLE_FLEET.md step 9): the long-nosed conventional cab, its sleeper and
/// the chassis behind it, fitted to the profile's axles and its own box.
/// </summary>
public class TractorTests
{
    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit, VehicleProfile Vehicle) Built(int id = 0)
    {
        var vehicle = MachineRegistry.VehicleFor("diesel_truck");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        var body = MeasuredBody.For("diesel_truck", "tractor", fit,
            MachineRegistry.Shell("diesel_truck").MaterialOf(BodyFace.Panel), id: id)!;
        return (body, fit, vehicle);
    }

    [Fact]
    public void The_tractor_is_an_anvil_1987_truck_inside_the_profiles_box()
    {
        var (body, fit, vehicle) = Built();
        var outline = MeasuredBody.Bodies["tractor"];
        Assert.Equal("Anvil", body.Make);
        Assert.Equal("truck", outline.Class);
        Assert.Equal(1987, outline.Year);
        var m = body.Mesh;
        Assert.InRange(m.BoundsMin.X, -fit.Width / 2f - 0.02f, -fit.Width / 2f + 0.05f);
        Assert.InRange(m.BoundsMax.X, fit.Width / 2f - 0.05f, fit.Width / 2f + 0.02f);
        Assert.InRange(m.BoundsMin.Y, 0f, 0.5f);
        Assert.InRange(m.BoundsMax.Y, fit.Height - 0.02f, fit.Height + 0.02f);
        Assert.InRange(m.BoundsMin.Z, -fit.Length / 2f - 0.05f, -fit.Length / 2f + 0.01f);
        Assert.InRange(m.BoundsMax.Z, fit.Length / 2f - 0.01f, fit.Length / 2f + 0.05f);
    }

    [Fact]
    public void The_tractor_cab_has_a_split_screen_on_the_1980s_and_one_pane_on_the_1990s()
    {
        var (body, fit, _) = Built();
        var outline = MeasuredBody.Bodies["tractor"];
        var doors = MeasuredBody.FittingsOf(outline, fit).Doors;
        Assert.Single(body.PartPieces, p => p.Kind == BodyParts.Kind.WindshieldDivider);
        var later = outline with { Year = 1995 };
        var parts = BodyParts.Build(later, fit, MeasuredBody.FittingsOf(later, fit).Doors, MeasuredBody.Makes["Anvil"]);
        Assert.DoesNotContain(parts.Pieces, p => p.Kind == BodyParts.Kind.WindshieldDivider);
    }

    [Fact]
    public void The_tractor_cab_has_its_visor_markers_handles_steps_and_arm_mirrors()
    {
        var (body, fit, _) = Built();
        var pieces = body.PartPieces;
        Assert.Single(pieces, p => p.Kind == BodyParts.Kind.SunVisor);
        var markers = pieces.Where(p => p.Kind == BodyParts.Kind.RoofMarker).ToList();
        Assert.Equal(5, markers.Count);
        Assert.All(markers, m => Assert.Equal(MeasuredBody.Slot.Indicator, m.Slot));
        var xs = markers.Select(m => m.Shape.Vertices.Average(v => v.X)).Order().ToArray();
        Assert.Equal(new[] { -0.94f, -0.24f, 0f, 0.24f, 0.94f }, xs.Select(x => MathF.Round(x, 2)).ToArray());
        Assert.Equal(2, pieces.Count(p => p.Kind == BodyParts.Kind.GrabHandle));
        Assert.Equal(4, pieces.Count(p => p.Kind == BodyParts.Kind.CabStep));
        Assert.Equal(2, pieces.Count(p => p.Kind == BodyParts.Kind.MirrorGlass));
        Assert.Equal(2, pieces.Count(p => p.Kind == BodyParts.Kind.MirrorHousing));
        Assert.Equal(2, pieces.Count(p => p.Kind == BodyParts.Kind.MirrorStalk));
        Assert.True(pieces.Where(p => p.Kind == BodyParts.Kind.MirrorGlass)
                          .SelectMany(p => p.Shape.Vertices).Max(v => MathF.Abs(v.X)) > fit.Width / 2f + 0.30f,
                    "the West Coast mirror heads stand on arms well outside the cab");
    }

    [Fact]
    public void The_chassis_spine_is_dark_and_the_frame_rails_sit_at_34_inches()
    {
        var (body, fit, _) = Built();
        var outline = MeasuredBody.Bodies["tractor"];
        float roofZ = MeasuredBody.ZOf(outline, fit, outline.Roof.X);
        byte floor = (byte)MeasuredBody.Slot.Floor, panel = (byte)MeasuredBody.Slot.Panel;
        var m = body.Mesh;
        int dark = 0;
        for (int t = 0; t < m.TriangleCount; t++)
        {
            int i = m.Indices[t * 3], j = m.Indices[t * 3 + 1], k = m.Indices[t * 3 + 2];
            float z = (m.Vertices[i].Z + m.Vertices[j].Z + m.Vertices[k].Z) / 3f;
            if (z < roofZ - 0.10f)
            {
                Assert.NotEqual(panel, m.TriangleSurface[t]);
                if (m.TriangleSurface[t] == floor) dark++;
            }
        }
        Assert.True(dark > 0, "the chassis spine is underbody dark, not painted");
        var rails = body.PartPieces.Where(p => p.Kind == BodyParts.Kind.FrameRail && p.Side != 0).ToList();
        Assert.Equal(2, rails.Count);
        Assert.All(rails, r =>
        {
            Assert.Equal(0.2699f, r.Shape.BoundsMax.Y - r.Shape.BoundsMin.Y, 3);
            Assert.InRange(r.Shape.Vertices.Max(v => MathF.Abs(v.X)), 0.4317f, 0.4319f);
            Assert.InRange(r.Shape.Vertices.Min(v => MathF.Abs(v.X)), 0.3441f, 0.3443f);
            Assert.InRange(r.Shape.BoundsMax.Z - r.Shape.BoundsMin.Z, 8.0f, 8.1f);
        });
        Assert.Single(body.PartPieces, p => p.Kind == BodyParts.Kind.DeckPlate);
    }

    [Fact]
    public void The_tractor_carries_two_full_round_tanks_strapped_under_the_doors_and_its_air_tanks_and_battery()
    {
        var (body, _, _) = Built();
        var pieces = body.PartPieces;
        var tanks = pieces.Where(p => p.Kind == BodyParts.Kind.FuelTank).ToList();
        Assert.Equal(2, tanks.Count);
        Assert.Equal(2, tanks.Select(t => t.Side).Distinct().Count());
        foreach (var tank in tanks)
        {
            var v = tank.Shape.Vertices;
            Assert.InRange(v.Max(p => p.Z) - v.Min(p => p.Z), 1.27f, 1.31f);
            Assert.InRange(v.Max(p => p.Y) - v.Min(p => p.Y), 0.61f, 0.70f);
            Assert.InRange(v.Min(p => p.Y), 0.30f, 0.34f);
            Assert.Equal(MeasuredBody.Slot.Chrome, tank.Slot);
        }
        Assert.Equal(4, pieces.Count(p => p.Kind == BodyParts.Kind.TankStrap));
        Assert.Equal(2, pieces.Count(p => p.Kind == BodyParts.Kind.AirTank));
        var box = Assert.Single(pieces, p => p.Kind == BodyParts.Kind.BatteryBox);
        Assert.True(box.Shape.BoundsMin.X < -0.7f && box.Shape.BoundsMax.Y < 1.0f);
    }

    [Fact]
    public void The_stack_rises_to_the_profiles_exhaust_height_at_its_offset_and_the_air_cleaner_sits_beside_the_cowl()
    {
        var (body, _, vehicle) = Built();
        var outline = MeasuredBody.Bodies["tractor"];
        Assert.Equal(vehicle.ExhaustHeight, outline.StackHeight);
        Assert.Equal(vehicle.ExhaustOffsetZ, outline.StackZ);
        var stack = Assert.Single(body.PartPieces, p => p.Kind == BodyParts.Kind.ExhaustStack);
        Assert.InRange(stack.Shape.BoundsMax.Y, vehicle.ExhaustHeight - 0.001f, vehicle.ExhaustHeight + 0.001f);
        Assert.All(stack.Shape.Vertices, v => Assert.InRange(v.Z, vehicle.ExhaustOffsetZ - 0.10f, vehicle.ExhaustOffsetZ + 0.10f));
        var cleaner = Assert.Single(body.PartPieces, p => p.Kind == BodyParts.Kind.AirCleaner);
        Assert.InRange(cleaner.Shape.Vertices.Average(v => v.Z), 2.9f, 3.4f);
        Assert.InRange(cleaner.Shape.BoundsMin.Y, 1.7f, 1.9f);
        Assert.True(cleaner.Shape.Vertices.Max(v => v.X) > 1.0f);
    }

    [Fact]
    public void The_fifth_wheel_rides_at_47_inches_over_the_deck_and_its_throat_is_clear_to_the_trailer()
    {
        var (body, _, _) = Built();
        var wheel = Assert.Single(body.PartPieces, p => p.Kind == BodyParts.Kind.FifthWheel);
        var deck = Assert.Single(body.PartPieces, p => p.Kind == BodyParts.Kind.DeckPlate);
        Assert.InRange(wheel.Shape.BoundsMax.Y, 1.192f, 1.195f);
        Assert.True(wheel.Shape.BoundsMin.Y >= deck.Shape.BoundsMax.Y - 0.002f,
                    "the fifth wheel sits on the deck plate, not through it");
        Assert.InRange(wheel.Shape.Vertices.Average(v => v.Z), -2.80f, -2.45f);
        Assert.True(wheel.Shape.BoundsMin.Z < -3.1f && wheel.Shape.BoundsMax.Z > -2.1f);
        // The plate has a centre slit open toward the rear (negative Z) for the kingpin: no plate vertex
        // crosses the centreline near the rear edge, and the notch apex sits inside the plate.
        Assert.DoesNotContain(wheel.Shape.Vertices, v => MathF.Abs(v.X) < 0.18f && v.Z < -2.70f);
        Assert.Contains(wheel.Shape.Vertices, v => MathF.Abs(v.X) < 0.02f && MathF.Abs(v.Z - (-2.647f)) < 0.02f);
        Assert.Equal(2, body.PartPieces.Count(p => p.Kind == BodyParts.Kind.FifthWheelBracket));
    }

    [Fact]
    public void The_gladhands_coil_at_the_back_of_the_cab_and_the_mud_flaps_and_quarter_fenders_sit_behind_the_tandem()
    {
        var (body, _, _) = Built();
        var pieces = body.PartPieces;
        var coils = pieces.Where(p => p.Kind == BodyParts.Kind.Gladhand).ToList();
        Assert.Equal(3, coils.Count);
        Assert.All(coils, c => Assert.All(c.Shape.Vertices, v => Assert.InRange(v.Z, -0.34f, -0.24f)));
        var flaps = pieces.Where(p => p.Kind == BodyParts.Kind.MudFlap).ToList();
        Assert.Equal(2, flaps.Count);
        Assert.All(flaps, f =>
        {
            Assert.Equal(MeasuredBody.Slot.Rubber, f.Slot);
            Assert.True(f.Shape.BoundsMin.Z < -4.15f);
            Assert.InRange(f.Shape.BoundsMin.Y, 0.20f, 0.25f);
        });
        var fenders = pieces.Where(p => p.Kind == BodyParts.Kind.QuarterFender).ToList();
        Assert.Equal(2, fenders.Count);
        Assert.All(fenders, f =>
        {
            Assert.Equal(MeasuredBody.Slot.Trim, f.Slot);
            Assert.True(f.Shape.BoundsMax.Y > 1.05f);
            Assert.InRange(f.Shape.BoundsMin.Z, -4.25f, -4.15f);
        });
    }

    [Fact]
    public void No_tractor_part_touches_a_tyre()
    {
        var (body, _, vehicle) = Built();
        var wheels = new List<(float X, float Y, float Z, float Radius, float Width)>();
        foreach (var wheel in VehicleWheels.Of(vehicle))
        {
            if (wheel.Tyres > 1)
            {
                float off = 0.5f * (wheel.Width + Wheels.Geometry.DualGap);
                wheels.Add((wheel.X - off, wheel.Y, wheel.Z, wheel.Radius, wheel.Width));
                wheels.Add((wheel.X + off, wheel.Y, wheel.Z, wheel.Radius, wheel.Width));
            }
            else wheels.Add((wheel.X, wheel.Y, wheel.Z, wheel.Radius, wheel.Width));
        }
        Assert.Equal(10, wheels.Count);
        foreach (var piece in body.PartPieces.Where(p => !BodyParts.IsCabin(p.Kind)))
            foreach (var v in piece.Shape.Vertices)
                foreach (var wheel in wheels)
                {
                    float dx = MathF.Abs(v.X - wheel.X);
                    float dy = v.Y - wheel.Y, dz = v.Z - wheel.Z;
                    if (dx > wheel.Width / 2f + 0.002f) continue;
                    Assert.True(dy * dy + dz * dz >= (wheel.Radius - 0.002f) * (wheel.Radius - 0.002f),
                                $"{piece.Kind} at {v} reaches into the tyre at ({wheel.X}, {wheel.Y}, {wheel.Z})");
                }
    }

    [Fact]
    public void The_tractor_wears_Budd_discs_with_bright_covers_and_no_whitewalls()
    {
        var (body, _, vehicle) = Built();
        var rims = body.Rims;
        Assert.NotNull(rims);
        Assert.NotEmpty(rims!);
        Assert.All(rims, r => Assert.Equal(RimKind.Budd, r.Kind));
        Assert.Contains(rims, r => r.Paint.Name == "chrome");
        Assert.Contains(rims, r => r.Paint.Name == "wheel silver");
        Assert.All(rims, r => Assert.Equal("chrome", r.TrimPaint.Name));
        var wheels = VehicleWheels.Of(vehicle);
        Assert.All(wheels, w =>
        {
            Assert.Equal(0.28575f, w.RimRadius, 4);
            Assert.Equal(0.507f, w.Radius, 3);
        });
    }

    [Fact]
    public void The_tractor_is_fleet_white_or_an_owner_operators_with_a_stripe_by_id()
    {
        var names = Enumerable.Range(1, 600).Select(id => MeasuredBody.LiveryNameFor("diesel_truck", id)).ToList();
        Assert.Equal(new[] { "fleet white", "owner operator" }, names.Distinct().Order().ToArray());
        Assert.InRange(names.Count(n => n == "fleet white") / 600f, 0.50f, 0.70f);
        Assert.InRange(names.Count(n => n == "owner operator") / 600f, 0.30f, 0.50f);
        int fleetId = Enumerable.Range(1, 600).First(id => MeasuredBody.LiveryNameFor("diesel_truck", id) == "fleet white");
        int ownerId = Enumerable.Range(1, 600).First(id => MeasuredBody.LiveryNameFor("diesel_truck", id) == "owner operator");
        Assert.Equal(MeasuredBody.LiveryNameFor("diesel_truck", fleetId), MeasuredBody.LiveryNameFor("diesel_truck", fleetId));

        var (fleet, _, _) = Built(fleetId);
        uint panel = 1u << (int)MeasuredBody.Slot.Panel, door = 1u << (int)MeasuredBody.Slot.Door;
        uint roof = 1u << (int)MeasuredBody.Slot.Roof, stripe = 1u << (int)MeasuredBody.Slot.Stripe;
        Assert.Equal(0u, fleet.PopularSlots & (panel | door | roof | stripe));
        Assert.Equal("fleet white", fleet.Coats.Single(c => (c.Surfaces & panel) != 0).Paint.Name);
        Assert.Equal("fleet white", fleet.Coats.Single(c => (c.Surfaces & stripe) != 0).Paint.Name);

        var (owner, _, _) = Built(ownerId);
        Assert.Equal(panel | door | roof, owner.PopularSlots & (panel | door | roof | stripe));
        Assert.Equal(0u, owner.PopularSlots & stripe);
        Assert.DoesNotContain(owner.Coats, c => (c.Surfaces & (panel | door | roof)) != 0 && c.Paint.Name == "fleet white");
        Assert.Equal("owner stripe", owner.Coats.Single(c => (c.Surfaces & stripe) != 0).Paint.Name);
        var stripeTris = Enumerable.Range(0, owner.Mesh.TriangleCount)
            .Where(t => owner.Mesh.TriangleSurface[t] == (byte)MeasuredBody.Slot.Stripe)
            .Select(t => (owner.Mesh.Vertices[owner.Mesh.Indices[t * 3]] + owner.Mesh.Vertices[owner.Mesh.Indices[t * 3 + 1]]
                        + owner.Mesh.Vertices[owner.Mesh.Indices[t * 3 + 2]]) / 3f).ToList();
        Assert.NotEmpty(stripeTris);
        Assert.All(stripeTris, v => Assert.InRange(v.Y, 1.30f, 2.15f));
        Assert.True(stripeTris.Max(v => v.Z) > 3.5f, "the owner-operator stripe runs over the long bonnet");
        Assert.True(stripeTris.Min(v => v.Z) < 0f, "the owner-operator stripe runs down the sleeper flank");

        Assert.Equal(new[] { RimKind.Budd }, owner.Rims!.Select(r => r.Kind).Distinct().ToArray());
        Assert.Equal(new[] { RimKind.Budd }, fleet.Rims!.Select(r => r.Kind).Distinct().ToArray());
    }
}
