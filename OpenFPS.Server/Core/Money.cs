using System.Globalization;

namespace OpenFPS.Server.Core;

/// <summary>
/// Money as a whole number of the currency's smallest unit, so nothing is ever rounded. The dollar is
/// named here once; a second currency is a second set of these names and rates, not a second ledger.
/// </summary>
public static class Money
{
    public const string Currency = "dollar";
    public const string CurrencyPlural = "dollars";
    public const string MinorUnit = "cent";
    public const string MinorUnitPlural = "cents";
    public const long MinorUnitsPerUnit = 100;

    /// <summary>
    /// The gold price the catalogue's gold is worth, in cents a troy ounce: the LBMA Gold Price PM of
    /// 4 December 2026, $3,725.60 (LBMA auction, as tabled by goldsilver.com's London Fix history).
    /// Prefabs carry the whole figure their mass and purity make of it; this names the one date and source.
    /// </summary>
    public const long GoldCentsPerTroyOunce = 372_560;

    /// <summary>"12 dollars 50", "1 dollar", "50 cents", "0 dollars": what a screen reader hears.</summary>
    public static string Format(long cents)
    {
        bool negative = cents < 0;
        ulong magnitude = negative ? (ulong)(-(cents + 1)) + 1UL : (ulong)cents;
        ulong dollars = magnitude / (ulong)MinorUnitsPerUnit;
        ulong rest = magnitude % (ulong)MinorUnitsPerUnit;
        string words;
        if (dollars == 0 && rest == 0) words = "0 " + CurrencyPlural;
        else if (dollars == 0) words = rest.ToString(CultureInfo.InvariantCulture) + " " + MinorUnitPlural;
        else
        {
            words = dollars.ToString(CultureInfo.InvariantCulture) + " "
                    + (dollars == 1 ? Currency : CurrencyPlural)
                    + (rest == 0 ? "" : " " + rest.ToString(CultureInfo.InvariantCulture));
        }
        return negative ? "-" + words : words;
    }

    /// <summary>
    /// An amount typed as dollars, or dollars and cents ("12", "12.50", "$12.5"), to whole cents. Parsed
    /// as text so no decimal arithmetic can round.
    /// </summary>
    public static bool TryParse(string text, out long cents)
    {
        cents = 0;
        text = text.Trim();
        if (text.StartsWith('$')) text = text[1..];
        if (text.Length == 0) return false;

        int dot = text.IndexOf('.');
        string whole = dot < 0 ? text : text[..dot];
        string fraction = dot < 0 ? "" : text[(dot + 1)..];
        if (whole.Length == 0 && fraction.Length == 0) return false;
        if (whole.Length == 0) whole = "0";
        if (fraction.Length > 2) return false;
        if (!AllDigits(whole) || !AllDigits(fraction)) return false;
        if (!long.TryParse(whole, NumberStyles.None, CultureInfo.InvariantCulture, out long dollars)) return false;

        long rest = 0;
        if (fraction.Length == 1) rest = (fraction[0] - '0') * 10;
        else if (fraction.Length == 2) rest = (fraction[0] - '0') * 10 + (fraction[1] - '0');

        if (dollars > (long.MaxValue - rest) / MinorUnitsPerUnit) return false;
        cents = dollars * MinorUnitsPerUnit + rest;
        return true;
    }

    private static bool AllDigits(string text)
    {
        foreach (char c in text) if (c is < '0' or > '9') return false;
        return true;
    }
}

/// <summary>Who an account belongs to. A kind, not a class, so a shop's till or a bank's account adds data.</summary>
public static class MoneyOwners
{
    public const string Player = "player";
    public const string World = "world";
}

/// <summary>What an account is for. Data, so a bank account or a shop's till needs no new code.</summary>
public static class MoneyAccountKinds
{
    public const string Wallet = "wallet";
    public const string Mint = "mint";
}

/// <summary>The account a movement starts or ends at: an owner (a player, the world) and a kind.</summary>
public readonly record struct MoneyAccountRef(string OwnerKind, string Owner, string Kind)
{
    public static MoneyAccountRef PlayerWallet(string player)
        => new(MoneyOwners.Player, player.Trim().ToLowerInvariant(), MoneyAccountKinds.Wallet);

    /// <summary>Where money first comes from: the world's mint, which goes negative as it issues.</summary>
    public static MoneyAccountRef WorldMint
        => new(MoneyOwners.World, MoneyOwners.World, MoneyAccountKinds.Mint);

    public MoneyAccountRef Normalized()
        => OwnerKind == MoneyOwners.Player ? this with { Owner = Owner.Trim().ToLowerInvariant() } : this;

    public bool IsMint => Normalized() == WorldMint;
}

/// <summary>One account's balance, for a test or an administrator.</summary>
public readonly record struct MoneyBalance(MoneyAccountRef Account, long Amount);
