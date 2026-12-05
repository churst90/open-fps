using System.Data.Common;

namespace OpenFPS.Server.Repositories;

/// <summary>
/// The ledger's three tables and their index. A fresh database gets them from AppDbContext; a database
/// made before the ledger gets them here, on the same migration path that adds users' newer columns.
/// </summary>
internal static class MoneySchema
{
    private static readonly string[] Statements =
    {
        """
        CREATE TABLE IF NOT EXISTS "MoneyAccounts" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_MoneyAccounts" PRIMARY KEY AUTOINCREMENT,
            "OwnerKind" TEXT NOT NULL,
            "Owner" TEXT NOT NULL,
            "Kind" TEXT NOT NULL,
            "Currency" TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_MoneyAccounts_OwnerKind_Owner_Kind_Currency"
            ON "MoneyAccounts" ("OwnerKind", "Owner", "Kind", "Currency");
        """,
        """
        CREATE TABLE IF NOT EXISTS "MoneyTransfers" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_MoneyTransfers" PRIMARY KEY AUTOINCREMENT,
            "Tick" INTEGER NOT NULL,
            "Reason" TEXT NOT NULL,
            "CausedBy" TEXT NOT NULL
        );
        """,
        """
        CREATE TABLE IF NOT EXISTS "MoneyEntries" (
            "Id" INTEGER NOT NULL CONSTRAINT "PK_MoneyEntries" PRIMARY KEY AUTOINCREMENT,
            "TransferId" INTEGER NOT NULL,
            "AccountId" INTEGER NOT NULL,
            "Amount" INTEGER NOT NULL,
            CONSTRAINT "FK_MoneyEntries_MoneyAccounts_AccountId"
                FOREIGN KEY ("AccountId") REFERENCES "MoneyAccounts" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_MoneyEntries_MoneyTransfers_TransferId"
                FOREIGN KEY ("TransferId") REFERENCES "MoneyTransfers" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_MoneyEntries_AccountId" ON "MoneyEntries" ("AccountId");""",
        """CREATE INDEX IF NOT EXISTS "IX_MoneyEntries_TransferId" ON "MoneyEntries" ("TransferId");""",
    };

    /// <summary>Whether any of the ledger's tables is still missing.</summary>
    public static bool Missing(DbConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name IN ('MoneyAccounts', 'MoneyTransfers', 'MoneyEntries');";
        return Convert.ToInt64(cmd.ExecuteScalar()) < 3;
    }

    /// <summary>Makes every table and index the ledger needs; safe to run on every start.</summary>
    public static void Ensure(DbConnection conn)
    {
        foreach (string sql in Statements)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
    }
}
