using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// A car's paint (docs/GRAPHICS.md, stage 4 step 6): picked by its id in the shares new cars are bought in, the
/// same on every client, and given to light road vehicles only.
/// </summary>
public class PaintsTests
{
    [Fact]
    public void Ten_thousand_cars_take_the_paints_in_their_shares()
    {
        const int Cars = 10_000;
        var count = Paints.All.ToDictionary(p => p.Name, _ => 0);
        for (int id = 1; id <= Cars; id++) count[Paints.Of(id).Name]++;
        float total = Paints.All.Sum(p => p.Share);
        foreach (var p in Paints.All)
        {
            double expected = Cars * p.Share / total;
            // Three standard deviations of a binomial count, and at least one car for the rarest.
            double sd = Math.Sqrt(expected * (1 - p.Share / total));
            Assert.InRange(count[p.Name], expected - 3 * sd - 1, expected + 3 * sd + 1);
        }
    }

    [Fact]
    public void A_car_is_the_same_paint_every_time_and_its_neighbours_differ()
    {
        Assert.Equal(Paints.Of(4211), Paints.Of(4211));
        // Ids handed out in turn are not one colour in a row.
        Assert.True(Enumerable.Range(100, 10).Select(Paints.Of).Distinct().Count() >= 4);
    }

    [Fact]
    public void The_shares_are_axaltas_2022_north_america_figures()
    {
        float Share(string family) => Paints.All.Where(p => p.Name.Contains(family)).Sum(p => p.Share);
        Assert.Equal(30f, Share("white"));
        Assert.Equal(20f, Share("gray"));
        Assert.Equal(19f, Share("black"));
        Assert.Equal(11f, Share("blue"));
        Assert.Equal(9f, Share("silver"));
        Assert.Equal(7f, Share("red"));
    }

    [Fact]
    public void Panels_doors_and_roof_are_painted_and_the_glass_and_floor_are_not()
    {
        foreach (var face in Enum.GetValues<BodyFace>())
            Assert.Equal(face is BodyFace.Panel or BodyFace.Door or BodyFace.Roof, (Paints.BodyFaces & (1u << (int)face)) != 0);
    }

    [Fact]
    public void Light_road_vehicles_take_popular_paint_and_fleets_and_racers_do_not()
    {
        Assert.True(ClientGraphicsSystem.TakesPopularPaint(OpenFPS.Models.MachineRegistry.VehicleFor("i4_economy")));
        Assert.True(ClientGraphicsSystem.TakesPopularPaint(OpenFPS.Models.MachineRegistry.VehicleFor("i4_midsize")));
        Assert.False(ClientGraphicsSystem.TakesPopularPaint(OpenFPS.Models.MachineRegistry.VehicleFor("school_bus_na")));
        Assert.False(ClientGraphicsSystem.TakesPopularPaint(OpenFPS.Models.MachineRegistry.VehicleFor("transit_bus")));
        Assert.False(ClientGraphicsSystem.TakesPopularPaint(OpenFPS.Models.MachineRegistry.VehicleFor("sportbike")));
    }
}
