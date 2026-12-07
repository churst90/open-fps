using System.Numerics;
using OpenFPS.Physics;
using OpenFPS.Server.Systems;

namespace OpenFPS.Server.Core;

/// <summary>
/// On a player: the food energy their body has to spend, and what running has taken out of them. The server's
/// alone; the client hears it as a percent in the stats and through H (docs/OPEN_WORLD.md 4.4).
/// </summary>
public struct EnergyComponent
{
    /// <summary>Food energy left, kilocalories, from 0 to <see cref="BodyEnergy.StoreKcal"/>.</summary>
    public float Kcal;

    /// <summary>0 to 1: what running has spent while energy is low. Full means a walk until it recovers.</summary>
    public float Fatigue;

    /// <summary>Whether running is spent, so the body walks until <see cref="Fatigue"/> is back to half.</summary>
    public bool Spent;

    /// <summary>Where the body stood last tick, for the distance it ran; <see cref="HasLast"/> false after a seat
    /// or a jump the legs did not make.</summary>
    public Vector3 Last;
    public bool HasLast;

    /// <summary>Which of <see cref="BodyEnergy.Bands"/> the body was last told it is in, so each is said once.</summary>
    public int Band;

    public EnergyComponent(float kcal)
    {
        Kcal = kcal;
        Fatigue = 0f;
        Spent = false;
        Last = Vector3.Zero;
        HasLast = false;
        Band = BodyEnergy.BandOf(kcal);
    }
}

/// <summary>
/// The body's food energy: a day's food when full, spent by being alive and by moving on foot, put back by
/// eating. Low energy shortens the run, by the same stamina law the city's walkers run on (Mind); nobody
/// dies of hunger (Cody, 2026-12-05, docs/OPEN_WORLD.md section 9, decision 4).
/// </summary>
public static class BodyEnergy
{
    /// <summary>
    /// A full store, kilocalories: one day's food for an adult, the 2000 kcal reference intake food labels are
    /// read against (US FDA Daily Values). Not the body's whole reserve, which is weeks; the part a meal tops up.
    /// </summary>
    public const float StoreKcal = 2000f;

    /// <summary>
    /// Spent by being alive, kilocalories a second: the resting rate of the game's 70 kg person, 1.75 m and 30
    /// years old, by Mifflin and St Jeor (1990), 1649 kcal a day. Counted only while the player is in the world.
    /// </summary>
    public const float RestingKcalPerSecond = 1649f / 86400f;

    /// <summary>
    /// What moving on foot costs over rest, kilocalories per kilogram per kilometre: about 1 for running at any
    /// speed (Margaria et al. 1963). The game's walk is a jog (BodyConstants.WalkSpeed), so the one figure
    /// serves the walk and the run.
    /// </summary>
    public const float RunKcalPerKgKm = 1.0f;

    /// <summary>
    /// The share of the store below which the run shortens: a game threshold, not a measurement. Above it the
    /// run lasts as long as it always has; below it the run lasts <see cref="Mind.RunSeconds"/> scaled down to
    /// nothing at empty, and a spent body walks for half of <see cref="Mind.RecoverySeconds"/>.
    /// </summary>
    public const float LowShare = 0.25f;

    /// <summary>The shares at which the player is told how hungry they are, highest first.</summary>
    public static readonly float[] Bands = { LowShare, 0.10f, 0f };

    /// <summary>What each band says, the band below <see cref="Bands"/>[i] at index i.</summary>
    private static readonly string[] Told =
    {
        "You are hungry. You will not run far until you eat.",
        "You are very hungry.",
        "You have no energy left. You cannot run until you eat.",
    };

    /// <summary>Energy as a whole percent of a full store, as the stats carry it.</summary>
    public static int Percent(float kcal) => (int)MathF.Ceiling(Math.Clamp(kcal / StoreKcal, 0f, 1f) * 100f - 1e-3f);

    /// <summary>How many of <see cref="Bands"/> the store is at or below: 0 above the first.</summary>
    public static int BandOf(float kcal)
    {
        int band = 0;
        float share = kcal / StoreKcal;
        foreach (float b in Bands) if (b == 0f ? kcal <= 0f : share < b) band++;
        return band;
    }

    /// <summary>
    /// How long the run lasts from rest at this store, seconds, or infinity above <see cref="LowShare"/>.
    /// </summary>
    public static float RunSeconds(float kcal)
    {
        float share = kcal / StoreKcal;
        return share >= LowShare ? float.PositiveInfinity : Mind.RunSeconds * MathF.Max(0f, share) / LowShare;
    }

    /// <summary>
    /// One tick of a body: <paramref name="ran"/> metres covered on foot at <paramref name="speed"/> m/s. Spends
    /// the store, runs the fatigue clock, and returns what to tell the player, or null.
    /// </summary>
    public static string? Spend(ref EnergyComponent e, float dt, float ran, float speed)
    {
        e.Kcal = MathF.Max(0f, e.Kcal - RestingKcalPerSecond * dt
                                      - RunKcalPerKgKm * BodyConstants.PersonMassKg * ran / 1000f);
        string? told = null;

        float lasts = RunSeconds(e.Kcal);
        if (float.IsPositiveInfinity(lasts))
        {
            e.Fatigue = 0f;
            e.Spent = false;
        }
        else
        {
            bool running = speed > BodyConstants.WalkSpeed + 0.1f;
            if (running && !e.Spent) e.Fatigue += lasts > 0f ? dt / lasts : 1f;
            else
            {
                e.Fatigue -= dt / Mind.RecoverySeconds;
                if (e.Fatigue <= 0.5f) e.Spent = false;
            }
            if (e.Kcal <= 0f) { e.Fatigue = 1f; e.Spent = true; }
            else if (e.Fatigue >= 1f)
            {
                if (!e.Spent) told = "You are out of breath.";
                e.Fatigue = 1f;
                e.Spent = true;
            }
            if (e.Fatigue < 0f) e.Fatigue = 0f;
        }

        int band = BandOf(e.Kcal);
        if (band > e.Band) told = Told[band - 1];
        e.Band = band;
        return told;
    }

    /// <summary>Food eaten: the store topped up, no higher than full. Returns the kilocalories taken in.</summary>
    public static float Eat(ref EnergyComponent e, float kcal)
    {
        float before = e.Kcal;
        e.Kcal = MathF.Min(StoreKcal, e.Kcal + MathF.Max(0f, kcal));
        e.Band = BandOf(e.Kcal);
        if (float.IsPositiveInfinity(RunSeconds(e.Kcal))) { e.Fatigue = 0f; e.Spent = false; }
        return e.Kcal - before;
    }
}
