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

    private static string CoatOf(MeasuredBody.Built body, MeasuredBody.Slot slot)
        => body.Coats.First(c => (c.Surfaces & (1u << (int)slot)) != 0).Paint.Name;
}
