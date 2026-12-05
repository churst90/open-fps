using System.Numerics;
using Arch.Core;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Repositories;
using Serilog;

namespace OpenFPS.Server.Core;

/// <summary>
/// Money: your wallet, paying somebody beside you, and the administrator's mint. The ledger does the
/// moving; these only say what happened in words.
/// </summary>
public partial class CommandHandler
{
    /// <summary>How near two players must stand to hand cash over, metres.</summary>
    public const float PayReachMetres = 3f;

    private MoneyLedger? Ledger(Action<IMessage> reply)
    {
        if (_ledger == null) Say(reply, "Money is not available on this server.");
        return _ledger;
    }

    /// <summary>/wallet: your balance in words.</summary>
    private void HandleWallet(UserSession session, Action<IMessage> reply)
    {
        var ledger = Ledger(reply); if (ledger == null) return;
        Say(reply, $"Your wallet has {Money.Format(ledger.WalletBalance(session.Username))}.");
    }

    /// <summary>
    /// /pay PLAYER AMOUNT: cash handed to somebody within reach. It uses the same ledger a cash item will,
    /// so when coins and notes come this rule can stay.
    /// </summary>
    private void HandlePay(UserSession session, string[] args, Action<IMessage> reply)
    {
        var ledger = Ledger(reply); if (ledger == null) return;
        if (args.Length < 2)
        {
            Say(reply, "Usage: /pay PLAYER AMOUNT — give cash to a player within 3 metres.");
            return;
        }
        if (!Money.TryParse(args[1], out long amount) || amount <= 0)
        {
            Say(reply, "Say an amount in dollars and cents, such as 12.50.");
            return;
        }
        if (OnlineSession(args[0]) is not { } to) { Say(reply, $"{args[0]} is not online."); return; }
        if (to == session) { Say(reply, "You cannot pay yourself."); return; }
        if (!TryGetBody(session, reply, out _, out _, out var mine)) return;
        if (to.Entity == Entity.Null || !_maps.TryGetMap(to.CurrentMapId, out var theirWorld, out _, out _, out _)
            || !theirWorld.IsAlive(to.Entity) || !theirWorld.Has<Transform>(to.Entity))
        {
            Say(reply, $"{to.Username} is not in the world right now.");
            return;
        }
        var theirs = theirWorld.Get<Transform>(to.Entity).Position;
        if (!string.Equals(session.CurrentMapId, to.CurrentMapId, StringComparison.OrdinalIgnoreCase)
            || Vector3.Distance(mine, theirs) > PayReachMetres)
        {
            Say(reply, $"You are too far from {to.Username} to hand over money; you need to be within 3 metres.");
            return;
        }

        if (!ledger.TryTransfer(MoneyAccountRef.PlayerWallet(session.Username), MoneyAccountRef.PlayerWallet(to.Username),
                                amount, "pay", _server.CurrentTick, session.Username, out string error))
        {
            Say(reply, error);
            return;
        }
        Say(reply, $"You paid {to.Username} {Money.Format(amount)}.");
        _server.SendToSession(to, new TextEvent { Text = $"{session.Username} paid you {Money.Format(amount)}." });
    }

    /// <summary>/mint PLAYER AMOUNT [REASON]: an administrator issues new money from the world's mint.</summary>
    private void HandleMint(UserSession session, string[] args, Action<IMessage> reply)
    {
        var ledger = Ledger(reply); if (ledger == null) return;
        if (args.Length < 2)
        {
            Say(reply, "Usage: /mint PLAYER AMOUNT [REASON] — issue new money from the world's mint.");
            return;
        }
        if (!TryFindUser(args[0], out var username, out _)) { Say(reply, $"There is no player called {args[0]}."); return; }
        if (!Money.TryParse(args[1], out long amount) || amount <= 0)
        {
            Say(reply, "Say an amount in dollars and cents, such as 12.50.");
            return;
        }
        string reason = args.Length > 2 ? string.Join(" ", args.Skip(2)) : "minted";
        if (!ledger.Mint(username, amount, reason, _server.CurrentTick, session.Username, out string error))
        {
            Say(reply, error);
            return;
        }
        Log.Information("Money: {Admin} minted {Amount} into {Player}'s wallet. {Reason}",
                        session.Username, Money.Format(amount), username, reason);
        Say(reply, $"Minted {Money.Format(amount)} into {username}'s wallet.");
        if (OnlineSession(username) is { } target)
            _server.SendToSession(target, new TextEvent { Text = $"{session.Username} put {Money.Format(amount)} into your wallet from the mint." });
    }
}
