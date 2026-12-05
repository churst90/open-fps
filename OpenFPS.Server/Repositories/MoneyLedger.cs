using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenFPS.Server.Core;

namespace OpenFPS.Server.Repositories;

/// <summary>
/// The money ledger. Every movement is one transfer row and two entries that sum to zero, written in one
/// database transaction, so a failure changes nothing and no bug can make or lose money. A balance is the
/// sum of an account's entries. Only the world's mint may go below zero; new money starts there negative.
/// </summary>
public sealed class MoneyLedger
{
    private readonly string _connectionString;

    public MoneyLedger(DbContextOptions<AppDbContext> options)
    {
        using var ctx = new AppDbContext(options);
        _connectionString = ctx.Database.GetConnectionString()
            ?? throw new InvalidOperationException("The money ledger needs the server's database connection.");
    }

    /// <summary>A player's wallet balance, making the wallet on first need.</summary>
    public long WalletBalance(string player)
    {
        var account = MoneyAccountRef.PlayerWallet(player);
        using var conn = Open();
        using var tx = conn.BeginTransaction(deferred: false);
        long id = AccountId(conn, tx, account);
        long balance = BalanceOf(conn, tx, id);
        tx.Commit();
        return balance;
    }

    /// <summary>One account's balance, zero if it has never been used.</summary>
    public long Balance(MoneyAccountRef account)
    {
        account = account.Normalized();
        using var conn = Open();
        long id = FindAccountId(conn, tx: null, account);
        return id < 0 ? 0 : BalanceOf(conn, tx: null, id);
    }

    /// <summary>
    /// Moves <paramref name="amount"/> from one account to another as one all-or-nothing transaction of
    /// two entries, with its reason, the server's tick and who caused it. False changes nothing.
    /// </summary>
    public bool TryTransfer(MoneyAccountRef from, MoneyAccountRef to, long amount, string reason, long tick,
                            string causedBy, out string error)
    {
        from = from.Normalized();
        to = to.Normalized();
        if (amount <= 0) { error = "The amount must be more than zero."; return false; }
        if (from == to) { error = "Money cannot be moved from an account to itself."; return false; }

        using var conn = Open();
        using var tx = conn.BeginTransaction(deferred: false);
        long fromId = AccountId(conn, tx, from);
        long toId = AccountId(conn, tx, to);
        long fromBalance = BalanceOf(conn, tx, fromId);
        long toBalance = BalanceOf(conn, tx, toId);
        if (!from.IsMint && fromBalance < amount) { error = "There is not enough money."; return false; }
        if (toBalance > long.MaxValue - amount) { error = "The amount is too large."; return false; }
        if (from.IsMint && fromBalance < long.MinValue + amount) { error = "The amount is too large."; return false; }

        long transferId;
        using (var insert = conn.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT INTO "MoneyTransfers" ("Tick", "Reason", "CausedBy") VALUES ($tick, $reason, $by)
                RETURNING "Id";
                """;
            insert.Parameters.AddWithValue("$tick", tick);
            insert.Parameters.AddWithValue("$reason", Clip(reason, 200));
            insert.Parameters.AddWithValue("$by", Clip(causedBy, 64));
            transferId = Convert.ToInt64(insert.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        AddEntry(conn, tx, transferId, fromId, -amount);
        AddEntry(conn, tx, transferId, toId, amount);
        tx.Commit();
        error = "";
        return true;
    }

    /// <summary>Issues new money from the world's mint into a player's wallet.</summary>
    public bool Mint(string player, long amount, string reason, long tick, string causedBy, out string error)
        => TryTransfer(MoneyAccountRef.WorldMint, MoneyAccountRef.PlayerWallet(player), amount, reason, tick,
                       causedBy, out error);

    /// <summary>The sum of every entry: always zero, the ledger's first promise.</summary>
    public long Total()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(SUM(\"Amount\"), 0) FROM \"MoneyEntries\";";
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Every account and its balance, in the order accounts were made.</summary>
    public IReadOnlyList<MoneyBalance> Balances()
    {
        using var conn = Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT a."OwnerKind", a."Owner", a."Kind", COALESCE(SUM(e."Amount"), 0)
            FROM "MoneyAccounts" a LEFT JOIN "MoneyEntries" e ON e."AccountId" = a."Id"
            GROUP BY a."Id"
            ORDER BY a."Id";
            """;
        var all = new List<MoneyBalance>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            all.Add(new MoneyBalance(new MoneyAccountRef(reader.GetString(0), reader.GetString(1), reader.GetString(2)),
                                     reader.GetInt64(3)));
        return all;
    }

    private SqliteConnection Open()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var timeout = conn.CreateCommand();
        timeout.CommandText = "PRAGMA busy_timeout = 5000;";
        timeout.ExecuteNonQuery();
        return conn;
    }

    private static long AccountId(SqliteConnection conn, SqliteTransaction tx, MoneyAccountRef account)
    {
        using (var insert = conn.CreateCommand())
        {
            insert.Transaction = tx;
            insert.CommandText = """
                INSERT OR IGNORE INTO "MoneyAccounts" ("OwnerKind", "Owner", "Kind", "Currency")
                VALUES ($ownerKind, $owner, $kind, $currency);
                """;
            insert.Parameters.AddWithValue("$ownerKind", account.OwnerKind);
            insert.Parameters.AddWithValue("$owner", account.Owner);
            insert.Parameters.AddWithValue("$kind", account.Kind);
            insert.Parameters.AddWithValue("$currency", Money.Currency);
            insert.ExecuteNonQuery();
        }
        long id = FindAccountId(conn, tx, account);
        if (id < 0) throw new InvalidOperationException("A money account could not be made.");
        return id;
    }

    private static long FindAccountId(SqliteConnection conn, SqliteTransaction? tx, MoneyAccountRef account)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT "Id" FROM "MoneyAccounts"
            WHERE "OwnerKind" = $ownerKind AND "Owner" = $owner AND "Kind" = $kind AND "Currency" = $currency;
            """;
        cmd.Parameters.AddWithValue("$ownerKind", account.OwnerKind);
        cmd.Parameters.AddWithValue("$owner", account.Owner);
        cmd.Parameters.AddWithValue("$kind", account.Kind);
        cmd.Parameters.AddWithValue("$currency", Money.Currency);
        object? found = cmd.ExecuteScalar();
        return found == null ? -1 : Convert.ToInt64(found, CultureInfo.InvariantCulture);
    }

    private static long BalanceOf(SqliteConnection conn, SqliteTransaction? tx, long accountId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT COALESCE(SUM(\"Amount\"), 0) FROM \"MoneyEntries\" WHERE \"AccountId\" = $id;";
        cmd.Parameters.AddWithValue("$id", accountId);
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static void AddEntry(SqliteConnection conn, SqliteTransaction tx, long transferId, long accountId, long amount)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO "MoneyEntries" ("TransferId", "AccountId", "Amount") VALUES ($transfer, $account, $amount);
            """;
        cmd.Parameters.AddWithValue("$transfer", transferId);
        cmd.Parameters.AddWithValue("$account", accountId);
        cmd.Parameters.AddWithValue("$amount", amount);
        cmd.ExecuteNonQuery();
    }

    private static string Clip(string text, int length)
        => string.IsNullOrEmpty(text) ? "" : text.Length <= length ? text : text[..length];
}
