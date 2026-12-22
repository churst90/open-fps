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
    private static (MeasuredBody.Built Body, MeasuredBody.Fit Fit, VehicleProfile Vehicle) Built()
    {
        var vehicle = MachineRegistry.VehicleFor("diesel_truck");
        var fit = VehicleWheels.BodyFitOf(vehicle, VehicleWheels.Of(vehicle))!.Value;
        var body = MeasuredBody.For("diesel_truck", "tractor", fit,
            MachineRegistry.Shell("diesel_truck").MaterialOf(BodyFace.Panel))!;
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
}
