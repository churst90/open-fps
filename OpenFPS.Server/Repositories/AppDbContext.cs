using Microsoft.EntityFrameworkCore;
using OpenFPS.Common.Components;

namespace OpenFPS.Server.Repositories;

/// <summary>The accounts database (SQLite, through EF Core).</summary>
public class AppDbContext : DbContext
{
    public DbSet<UserRecord> Users => Set<UserRecord>();
    public DbSet<MoneyAccountRecord> MoneyAccounts => Set<MoneyAccountRecord>();
    public DbSet<MoneyTransferRecord> MoneyTransfers => Set<MoneyTransferRecord>();
    public DbSet<MoneyEntryRecord> MoneyEntries => Set<MoneyEntryRecord>();

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserRecord>(b =>
        {
            b.HasKey(u => u.Username);
            b.Property(u => u.Username).HasMaxLength(64);
            b.Property(u => u.PasswordHash).IsRequired();
            b.Property(u => u.Role).HasConversion<string>();
            b.Property(u => u.LastLoginAddress).HasMaxLength(64);
            b.Property(u => u.LastFailedAddress).HasMaxLength(64);
            b.Property(u => u.RealName).HasMaxLength(64);
        });

        modelBuilder.Entity<MoneyAccountRecord>(b =>
        {
            b.HasKey(a => a.Id);
            b.Property(a => a.OwnerKind).HasMaxLength(32).IsRequired();
            b.Property(a => a.Owner).HasMaxLength(64).IsRequired();
            b.Property(a => a.Kind).HasMaxLength(32).IsRequired();
            b.Property(a => a.Currency).HasMaxLength(16).IsRequired();
            b.HasIndex(a => new { a.OwnerKind, a.Owner, a.Kind, a.Currency }).IsUnique();
        });

        modelBuilder.Entity<MoneyTransferRecord>(b =>
        {
            b.HasKey(t => t.Id);
            b.Property(t => t.Reason).HasMaxLength(200).IsRequired();
            b.Property(t => t.CausedBy).HasMaxLength(64).IsRequired();
        });

        modelBuilder.Entity<MoneyEntryRecord>(b =>
        {
            b.HasKey(e => e.Id);
            b.HasIndex(e => e.AccountId);
            b.HasIndex(e => e.TransferId);
            b.HasOne<MoneyAccountRecord>().WithMany().HasForeignKey(e => e.AccountId);
            b.HasOne<MoneyTransferRecord>().WithMany().HasForeignKey(e => e.TransferId);
        });
    }
}

/// <summary>A row of the accounts table. The fields are described on <see cref="UserData"/>.</summary>
public class UserRecord
{
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Player;

    // EnsureCreated does not alter a table that already exists: every column below reaches an older
    // database through SqliteUserRepository.UpgradeSchema. Keep the two in step.
    public DateTime? CreatedUtc { get; set; }
    public DateTime? LastLoginUtc { get; set; }
    public string? LastLoginAddress { get; set; }
    public int FailedLogins { get; set; }
    public DateTime? LastFailedUtc { get; set; }
    public string? LastFailedAddress { get; set; }
    public string? RealName { get; set; }
    public string? Permissions { get; set; }
    public string? CustomRole { get; set; }
    public string? PlayerState { get; set; }
    public string? Belongings { get; set; }
    public DateTime? BannedUtc { get; set; }
    public DateTime? BannedUntilUtc { get; set; }
    public string? BannedBy { get; set; }
    public string? BanReason { get; set; }
}

/// <summary>One account in the money ledger. Its balance is the sum of its entries, never a stored number.</summary>
public class MoneyAccountRecord
{
    public long Id { get; set; }
    public string OwnerKind { get; set; } = string.Empty;
    public string Owner { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
}

/// <summary>One movement of money: its reason, the tick it happened and who caused it.</summary>
public class MoneyTransferRecord
{
    public long Id { get; set; }
    public long Tick { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string CausedBy { get; set; } = string.Empty;
}

/// <summary>One side of a transfer: what an account gave (negative) or received (positive).</summary>
public class MoneyEntryRecord
{
    public long Id { get; set; }
    public long TransferId { get; set; }
    public long AccountId { get; set; }
    public long Amount { get; set; }
}
