using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using Serilog;

namespace OpenFPS.Server.Core;

/// <summary>
/// Food, energy and health (docs/OPEN_WORLD.md 4.4): using what you hold, how you are, and a developer's way to
/// set somebody's energy to hear the run shorten.
/// </summary>
public partial class CommandHandler
{
    /// <summary>/use [THING], /eat, /drink and the U key on foot: eats or uses what is in your hands.</summary>
    private void HandleUse(UserSession session, string[] args, Action<IMessage> reply)
    {
        var svc = Hands(reply); if (svc == null) return;
        svc.Use(session, string.Join(" ", args), out string message);
        Say(reply, message);
    }

    /// <summary>/health: health and energy in words, what H says, for a client with no H key.</summary>
    private void HandleHealth(UserSession session, Action<IMessage> reply)
    {
        if (!TryGetBody(session, reply, out var world, out _, out _)) return;
        var body = session.Entity;
        int health = 100;
        if (world.Has<HealthComponent>(body))
        {
            var h = world.Get<HealthComponent>(body);
            health = h.Current * 100 / Math.Max(1, h.Max);
        }
        int energy = world.Has<EnergyComponent>(body) ? BodyEnergy.Percent(world.Get<EnergyComponent>(body).Kcal) : 100;
        Say(reply, $"Health {health} percent, energy {energy} percent.");
    }

    /// <summary>/feed [PLAYER] PERCENT: sets food energy, to test the run's shortening without hours of play.</summary>
    private void HandleFeed(UserSession session, string[] args, Action<IMessage> reply)
    {
        if (args.Length is < 1 or > 2 || !int.TryParse(args[^1], out int percent) || percent is < 0 or > 100)
        {
            Say(reply, "Usage: /feed [PLAYER] PERCENT — set food energy, 0 to 100.");
            return;
        }
        var who = session;
        if (args.Length == 2)
        {
            if (OnlineSession(args[0]) is not { } named) { Say(reply, $"{args[0]} is not online."); return; }
            who = named;
        }
        if (who.Entity == Entity.Null || !_maps.TryGetMap(who.CurrentMapId, out var world, out _, out _, out _)
            || !world.IsAlive(who.Entity))
        {
            Say(reply, $"{who.Username} is not in the world right now.");
            return;
        }
        var fed = new EnergyComponent(BodyEnergy.StoreKcal * percent / 100f);
        if (world.Has<EnergyComponent>(who.Entity))
        {
            var last = world.Get<EnergyComponent>(who.Entity);
            world.Set(who.Entity, fed with { Last = last.Last, HasLast = last.HasLast });
        }
        else world.Add(who.Entity, fed);
        Log.Information("{Admin} set {Player}'s energy to {Percent} percent.", session.Username, who.Username, percent);
        Say(reply, who == session ? $"Your energy is {percent} percent." : $"{who.Username}'s energy is {percent} percent.");
    }
}
