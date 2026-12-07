using OpenFPS.Common;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Systems;

namespace OpenFPS.Tests;

/// <summary>
/// The body's food energy (docs/OPEN_WORLD.md 4.4): what being alive and running cost, the run shortened when it
/// is low by the walkers' own stamina law, and nobody dying of it.
/// </summary>
public class BodyEnergyTests
{
    [Fact]
    public void ADayAtRestSpendsTheRestingRate()
    {
        var e = new EnergyComponent(BodyEnergy.StoreKcal);
        for (int i = 0; i < 24 * 60; i++) BodyEnergy.Spend(ref e, 60f, 0f, 0f);
        Assert.Equal(BodyEnergy.StoreKcal - 1649f, e.Kcal, 1f);
    }

    [Fact]
    public void AKilometreOnFootCostsAKilocaloriePerKilogram()
    {
        var e = new EnergyComponent(BodyEnergy.StoreKcal);
        float dt = 0.05f, speed = BodyConstants.SprintSpeed, metres = 0f;
        while (metres < 1000f) { BodyEnergy.Spend(ref e, dt, speed * dt, speed); metres += speed * dt; }
        float rest = BodyEnergy.RestingKcalPerSecond * (1000f / speed);
        Assert.Equal(BodyEnergy.StoreKcal - BodyConstants.PersonMassKg - rest, e.Kcal, 1f);
    }

    [Fact]
    public void AboveAQuarterTheRunNeverTires()
    {
        var e = new EnergyComponent(BodyEnergy.StoreKcal * 0.3f);
        for (int i = 0; i < 20 * 600; i++) BodyEnergy.Spend(ref e, 0.05f, 0f, BodyConstants.SprintSpeed);
        Assert.False(e.Spent);
        Assert.Equal(0f, e.Fatigue);
    }

    [Fact]
    public void BelowAQuarterTheRunShortensAndAWalkBringsItBack()
    {
        // At a fifth of the store the run lasts four fifths of the walkers' two minutes.
        var e = new EnergyComponent(BodyEnergy.StoreKcal * 0.2f);
        Assert.Equal(Mind.RunSeconds * 0.8f, BodyEnergy.RunSeconds(e.Kcal), 1f);
        float ran = 0f;
        string? said = null;
        while (!e.Spent && ran < 200f) { said = BodyEnergy.Spend(ref e, 0.05f, 0f, BodyConstants.SprintSpeed) ?? said; ran += 0.05f; }
        Assert.True(e.Spent);
        Assert.InRange(ran, Mind.RunSeconds * 0.79f, Mind.RunSeconds * 0.82f);
        Assert.Equal("You are out of breath.", said);

        // Walking, it comes back once half the fatigue is gone: half the walkers' recovery.
        float walked = 0f;
        while (e.Spent && walked < 400f) { BodyEnergy.Spend(ref e, 0.05f, 0f, BodyConstants.WalkSpeed); walked += 0.05f; }
        Assert.False(e.Spent);
        Assert.Equal(Mind.RecoverySeconds / 2f, walked, 1f);
    }

    [Fact]
    public void EmptyThereIsNoRunAndEatingGivesItBack()
    {
        var e = new EnergyComponent(0f);
        BodyEnergy.Spend(ref e, 0.05f, 0f, 0f);
        Assert.True(e.Spent);
        Assert.Equal(0f, e.Kcal);
        BodyEnergy.Eat(ref e, 1000f);
        Assert.False(e.Spent);
        Assert.Equal(1000f, e.Kcal);
        Assert.Equal(BodyEnergy.StoreKcal, BodyEnergy.Eat(ref e, 5000f) + 1000f);
        Assert.Equal(BodyEnergy.StoreKcal, e.Kcal);
    }

    [Fact]
    public void EachHungerIsSaidOnceOnTheWayDown()
    {
        var e = new EnergyComponent(BodyEnergy.StoreKcal * 0.26f);
        var said = new List<string>();
        float speed = BodyConstants.WalkSpeed, dt = 0.5f;
        while (e.Kcal > 0f)
            if (BodyEnergy.Spend(ref e, dt, speed * dt * 40f, speed * 40f) is { } s && s != "You are out of breath.") said.Add(s);
        Assert.Equal(new[]
        {
            "You are hungry. You will not run far until you eat.",
            "You are very hungry.",
            "You have no energy left. You cannot run until you eat.",
        }, said);
    }

    [Fact]
    public void ASpentRunIsAWalkInTheStatsTheClientPredicts()
    {
        using var world = Arch.Core.World.Create();
        var body = world.Create(new EnergyComponent(BodyEnergy.StoreKcal));
        var lookup = new Dictionary<int, Arch.Core.Entity>();
        Assert.Equal(0f, HandsService.SpeedLimit(world, body, lookup));
        world.Set(body, new EnergyComponent(0f) { Spent = true });
        Assert.Equal(PhysicsConstants.WalkSpeed, HandsService.SpeedLimit(world, body, lookup));
    }

    [Fact]
    public void HSaysHealthThenEnergy()
    {
        var state = new OpenFPS.Client.Core.LocalPlayerState { Health = 80, Energy = 23 };
        Assert.Equal("80 percent, energy 23 percent", OpenFPS.Client.Core.Session.ClientGameSession.HealthReadout(state));
    }

    [Theory]
    [InlineData(2000f, 100)]
    [InlineData(1990f, 100)]
    [InlineData(1980f, 99)]
    [InlineData(1f, 1)]
    [InlineData(0f, 0)]
    public void ThePercentIsWholeAndOnlyZeroWhenEmpty(float kcal, int percent)
        => Assert.Equal(percent, BodyEnergy.Percent(kcal));
}
