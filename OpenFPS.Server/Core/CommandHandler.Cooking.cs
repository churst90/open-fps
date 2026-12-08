using System.Globalization;
using Arch.Core;
using OpenFPS.Common.Networking;
using OpenFPS.Common;

namespace OpenFPS.Server.Core;

/// <summary>
/// Cooking by typing (docs/COOKING.md 3): a burner's knob, filling a pan at a tap and pouring it out, for what E
/// and putting down do by key.
/// </summary>
public partial class CommandHandler
{
    private static readonly string[] SettingWords = { "off", "low", "medium", "high" };

    /// <summary>/heat [BURNER|PAN] off|low|medium|high: turns the burner under a pan, or a named burner.</summary>
    private void HandleHeat(UserSession session, string[] args, Action<IMessage> reply)
    {
        var svc = Hands(reply); if (svc == null) return;
        int setting = args.Length == 0 ? -1 : Array.IndexOf(SettingWords, args[^1].ToLowerInvariant());
        if (setting < 0)
        {
            Say(reply, "Usage: /heat [BURNER or PAN] off, low, medium or high — as /heat saucepan low, or /heat front left high.");
            return;
        }
        svc.Heat(session, string.Join(" ", args[..^1]), setting, _server.Clock.WorldTime, out string message, out var hob);
        if (hob != Entity.Null) _server.SyncAudioComponent(hob.Id);
        Say(reply, message);
    }

    /// <summary>/fill [AMOUNT]: fills the pan you hold at the tap you stand at, by litres or US quarts in your units;
    /// without an amount, three quarters of its room.</summary>
    private void HandleFill(UserSession session, string[] args, Action<IMessage> reply)
    {
        var svc = Hands(reply); if (svc == null) return;
        float? litres = null;
        if (args.Length > 0)
        {
            if (!float.TryParse(args[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float typed) || typed <= 0f)
            {
                Say(reply, $"Usage: /fill [AMOUNT] — how much water, in {(session.Units == UnitSystem.US ? "quarts" : "litres")}.");
                return;
            }
            litres = UnitWords.VolumeToLitres(typed, session.Units);
        }
        if (svc.HeldPan(session) == null) { Say(reply, "You are not holding a pan or a kettle."); return; }
        if (!_server.FillAtTap(session, litres, text => Say(reply, text))) Say(reply, "There is no tap within reach.");
    }

    /// <summary>/empty: pours the water out of the pan you hold.</summary>
    private void HandleEmpty(UserSession session, Action<IMessage> reply)
    {
        var svc = Hands(reply); if (svc == null) return;
        if (svc.HeldPan(session) is not { } pan) { Say(reply, "You are not holding a pan or a kettle."); return; }
        float had = svc.Water(session, pan, 0f);
        if (had <= 0f) { Say(reply, "It has no water in it."); return; }
        svc.Water(session, pan, -had);
        Say(reply, $"You pour out {UnitWords.Volume(had, session.Units)} of water.");
    }
}
