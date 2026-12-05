using System.Numerics;
using Arch.Core;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;

namespace OpenFPS.Tests;

/// <summary>
/// The ledger's promises: every entry is half of a transfer that sums to zero, only the world's mint may
/// go below zero, a failed transfer changes nothing, a restart keeps every balance, and two threads
/// moving money at once cannot break any of it.
/// </summary>
public class MoneyLedgerTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "openfps-money-" + Guid.NewGuid().ToString("N"));
    private readonly DbContextOptions<AppDbContext> _options;

    public MoneyLedgerTests()
    {
        Directory.CreateDirectory(_dir);
        string file = Path.Combine(_dir, "money.db");
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={file}").Options;
        using var conn = new SqliteConnection($"Data Source={file}");
        conn.Open();
        MoneySchema.Ensure(conn);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private MoneyLedger Open() => new(_options);
    private static MoneyAccountRef Wallet(string player) => MoneyAccountRef.PlayerWallet(player);

    [Theory]
    [InlineData(1250, "12 dollars 50")]
    [InlineData(100, "1 dollar")]
    [InlineData(50, "50 cents")]
    [InlineData(0, "0 dollars")]
    [InlineData(101, "1 dollar 1")]
    [InlineData(1201, "12 dollars 1")]
    [InlineData(99, "99 cents")]
    [InlineData(-1250, "-12 dollars 50")]
    public void MoneyIsSaidTheWayCodyAsked(long cents, string words)
        => Assert.Equal(words, Money.Format(cents));

    [Theory]
    [InlineData("12.50", 1250)]
    [InlineData("12", 1200)]
    [InlineData("12.5", 1250)]
    [InlineData(".50", 50)]
    [InlineData("$12.50", 1250)]
    [InlineData("0.01", 1)]
    [InlineData("0", 0)]
    public void AnAmountIsParsedWithoutRounding(string typed, long cents)
    {
        Assert.True(Money.TryParse(typed, out long parsed), typed);
        Assert.Equal(cents, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("12.345")]
    [InlineData("-1")]
    [InlineData("one")]
    [InlineData("$")]
    public void AnAmountThatIsNotMoneyIsRefused(string typed)
        => Assert.False(Money.TryParse(typed, out _));

    [Fact]
    public void ManyRandomTransfersKeepEveryInvariant()
    {
        var ledger = Open();
        string[] names = { "alice", "bob", "carol", "dave", "erin" };
        foreach (string name in names)
            Assert.True(ledger.Mint(name, 100_000, "start", 0, "test", out string why), why);

        var random = new Random(20261205);
        int moved = 0, refused = 0;
        for (int i = 0; i < 600; i++)
        {
            int f = random.Next(names.Length + 1);
            int t = random.Next(names.Length + 1);
            var from = f < names.Length ? Wallet(names[f]) : MoneyAccountRef.WorldMint;
            var to = t < names.Length ? Wallet(names[t]) : MoneyAccountRef.WorldMint;
            long amount = random.Next(1, 50_001);
            if (ledger.TryTransfer(from, to, amount, "random", i, "test", out _)) moved++;
            else refused++;

            Assert.Equal(0, ledger.Total());
            foreach (var balance in ledger.Balances())
                if (!balance.Account.IsMint)
                    Assert.True(balance.Amount >= 0, $"{balance.Account} went to {balance.Amount} at step {i}");
        }
        Assert.True(moved > 0, "no transfer succeeded");
        Assert.True(refused > 0, "no transfer was refused");

        using var ctx = new AppDbContext(_options);
        var transfers = ctx.MoneyTransfers.AsNoTracking().ToList();
        var entries = ctx.MoneyEntries.AsNoTracking().ToList();
        Assert.Equal(moved + names.Length, transfers.Count);
        Assert.Equal(transfers.Count * 2, entries.Count);
        foreach (var group in entries.GroupBy(e => e.TransferId))
            Assert.Equal(0, group.Sum(e => e.Amount));
        Assert.All(transfers, t => Assert.False(string.IsNullOrEmpty(t.Reason)));
        Assert.All(transfers, t => Assert.Equal("test", t.CausedBy));
    }

    [Fact]
    public void AFailedTransferChangesNothing()
    {
        var ledger = Open();
        Assert.True(ledger.Mint("alice", 500, "start", 0, "test", out string why), why);
        long total = ledger.Total();
        var balances = ledger.Balances();
        using var ctx = new AppDbContext(_options);
        int transfers = ctx.MoneyTransfers.Count(), entries = ctx.MoneyEntries.Count();

        Assert.False(ledger.TryTransfer(Wallet("alice"), Wallet("bob"), 501, "too much", 1, "test", out _));
        Assert.False(ledger.TryTransfer(Wallet("alice"), Wallet("bob"), 0, "zero", 2, "test", out _));
        Assert.False(ledger.TryTransfer(Wallet("alice"), Wallet("bob"), -5, "negative", 3, "test", out _));
        Assert.False(ledger.TryTransfer(Wallet("alice"), Wallet("alice"), 5, "self", 4, "test", out _));

        Assert.Equal(total, ledger.Total());
        Assert.Equal(balances, ledger.Balances());
        Assert.Equal(transfers, ctx.MoneyTransfers.Count());
        Assert.Equal(entries, ctx.MoneyEntries.Count());
    }

    [Fact]
    public void AnOlderDatabaseGetsTheLedgerTablesOnStartup()
    {
        string file = Path.Combine(_dir, "older.db");
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite($"Data Source={file}").Options;
        using (var ctx = new AppDbContext(options)) ctx.Database.EnsureCreated();
        using (var conn = new SqliteConnection($"Data Source={file}"))
        {
            conn.Open();
            using var drop = conn.CreateCommand();
            drop.CommandText = """DROP TABLE "MoneyEntries"; DROP TABLE "MoneyTransfers"; DROP TABLE "MoneyAccounts";""";
            drop.ExecuteNonQuery();
        }

        _ = new SqliteUserRepository(options, workFactor: 4);

        using (var conn = new SqliteConnection($"Data Source={file}"))
        {
            conn.Open();
            Assert.False(MoneySchema.Missing(conn));
        }
        var ledger = new MoneyLedger(options);
        Assert.True(ledger.Mint("alice", 750, "after upgrade", 1, "test", out string why), why);
        Assert.Equal(750, ledger.WalletBalance("alice"));
        Assert.Equal(0, ledger.Total());
    }

    [Fact]
    public void ARestartKeepsEveryBalance()
    {
        var first = Open();
        Assert.True(first.Mint("alice", 1234, "start", 10, "test", out string why), why);
        Assert.True(first.TryTransfer(Wallet("alice"), Wallet("bob"), 234, "pay", 11, "alice", out why), why);

        var second = Open();

        Assert.Equal(1000, second.WalletBalance("alice"));
        Assert.Equal(234, second.WalletBalance("bob"));
        Assert.Equal(-1234, second.Balance(MoneyAccountRef.WorldMint));
        Assert.Equal(0, second.Total());
    }

    [Fact]
    public async Task TwoThreadsMovingMoneyKeepTheBooks()
    {
        var ledger = Open();
        Assert.True(ledger.Mint("alice", 1_000_000, "start", 0, "test", out string why), why);
        Assert.True(ledger.Mint("bob", 1_000_000, "start", 0, "test", out why), why);

        var one = Task.Run(() =>
        {
            var mine = Open();
            for (int i = 0; i < 100; i++)
                Assert.True(mine.TryTransfer(Wallet("alice"), Wallet("bob"), i + 1, "two threads", i, "one", out string e), e);
        });
        var two = Task.Run(() =>
        {
            var mine = Open();
            for (int i = 0; i < 100; i++)
                Assert.True(mine.TryTransfer(Wallet("bob"), Wallet("alice"), 200 - i, "two threads", i, "two", out string e), e);
        });
        await Task.WhenAll(one, two);

        Assert.Equal(0, ledger.Total());
        Assert.Equal(-2_000_000, ledger.Balance(MoneyAccountRef.WorldMint));
        Assert.Equal(2_000_000, ledger.WalletBalance("alice") + ledger.WalletBalance("bob"));
        Assert.All(ledger.Balances(), b => Assert.True(b.Account.IsMint || b.Amount >= 0));
    }
}

/// <summary>The commands' words and refusals: /wallet, /pay within reach, and the administrator's /mint.</summary>
public class MoneyCommandTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "openfps-money-cmd-" + Guid.NewGuid().ToString("N"));
    private readonly SqliteUserRepository _users;
    private readonly MoneyLedger _ledger;
    private readonly MapManager _maps;
    private readonly SessionManager _sessions = new();
    private readonly GameServer _server;
    private readonly CommandHandler _commands;
    private readonly List<(UserSession To, IMessage What)> _sent = new();

    public MoneyCommandTests()
    {
        Directory.CreateDirectory(Path.Combine(_dir, "maps"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "maps", "default.json"), Path.Combine(_dir, "maps", "default.json"));
        _maps = new MapManager(new MapRepository(Path.Combine(_dir, "maps")),
                               new PrefabRepository(Path.Combine(AppContext.BaseDirectory, "prefabs")));
        _maps.Initialize();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={Path.Combine(_dir, "accounts.db")}").Options;
        _users = new SqliteUserRepository(options, workFactor: 4);
        _ledger = new MoneyLedger(options);
        _server = new GameServer(_users, _ledger);
        _server.Attach(_maps, _sessions);
        _server.Sent = (to, what) => _sent.Add((to, what));
        _commands = new CommandHandler(_sessions, _maps, _server, users: _users, ledger: _ledger);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        try { Directory.Delete(_dir, true); } catch { }
    }

    private UserSession Online(string name, int id, UserRole role = UserRole.Player, float east = 0f, float north = 0f)
    {
        _users.AddUser(name, "long enough", role);
        Assert.True(_maps.TryGetMap("default", out var world, out _, out _, out _));
        var entity = world.Create(new Transform { Position = new Vector3(east, 2, north), Rotation = Quaternion.Identity },
                                  new Velocity(), new PlayerComponent { ConnectionId = id, Username = name, Role = role }, EntityType.Player);
        _maps.IndexEntity("default", entity);
        var session = new UserSession
        {
            ConnectionId = id, Username = name, Role = role, Entity = entity, CurrentMapId = "default",
            IsTextClient = true, RemoteAddress = "192.0.2.10", Welcomed = true,
        };
        _sessions.AddSession(id, session);
        return session;
    }

    private List<string> Run(UserSession who, string command, params string[] args)
    {
        var replies = new List<string>();
        _commands.HandleTextCommand(who.ConnectionId, new TextCommand { Command = command, Args = args },
            m => { if (m is TextEvent t) replies.Add(t.Text); });
        _server.DrainCommandBuffer();
        return replies;
    }

    [Fact]
    public void WalletSaysTheBalanceInWords()
    {
        var alice = Online("alice", 1);
        Assert.Equal("Your wallet has 0 dollars.", Assert.Single(Run(alice, "wallet")));

        Assert.True(_ledger.Mint("alice", 1250, "test", 0, "test", out string why), why);

        Assert.Equal("Your wallet has 12 dollars 50.", Assert.Single(Run(alice, "wallet")));
    }

    [Fact]
    public void TheAdminMintsAndThePlayerHearsIt()
    {
        var cody = Online("cody", 1, UserRole.Admin);
        var alice = Online("alice", 2);

        string said = Assert.Single(Run(cody, "mint", "alice", "12.50", "a test"));

        Assert.Equal("Minted 12 dollars 50 into alice's wallet.", said);
        Assert.Equal(1250, _ledger.WalletBalance("alice"));
        Assert.Equal(-1250, _ledger.Balance(MoneyAccountRef.WorldMint));
        Assert.Contains(_sent, m => m.To == alice && m.What is TextEvent t
                                    && t.Text == "cody put 12 dollars 50 into your wallet from the mint.");
    }

    [Fact]
    public void APlayerCannotMint()
    {
        var alice = Online("alice", 1);

        Assert.Equal("You do not have permission to execute this command.", Assert.Single(Run(alice, "mint", "alice", "1")));
        Assert.Equal(0, _ledger.WalletBalance("alice"));
    }

    [Fact]
    public void ADeveloperCannotMint()
    {
        var dev = Online("dev", 1, UserRole.Dev);

        Assert.Equal("You do not have permission to execute this command.", Assert.Single(Run(dev, "mint", "dev", "1")));
        Assert.Equal(0, _ledger.WalletBalance("dev"));
    }

    [Fact]
    public void MintRefusesAPlayerWhoDoesNotExist()
    {
        var cody = Online("cody", 1, UserRole.Admin);

        Assert.Equal("There is no player called nobody.", Assert.Single(Run(cody, "mint", "nobody", "1")));
    }

    [Fact]
    public void PayMovesMoneyAndTellsBothPlayers()
    {
        var alice = Online("alice", 1);
        var bob = Online("bob", 2, north: 2f);
        Assert.True(_ledger.Mint("alice", 1000, "start", 0, "test", out string why), why);

        Assert.Equal("You paid bob 1 dollar 50.", Assert.Single(Run(alice, "pay", "bob", "1.50")));

        Assert.Equal(850, _ledger.WalletBalance("alice"));
        Assert.Equal(150, _ledger.WalletBalance("bob"));
        Assert.Contains(_sent, m => m.To == bob && m.What is TextEvent t && t.Text == "alice paid you 1 dollar 50.");
    }

    [Fact]
    public void PayRefusesSomebodyTooFarAwayAndMovesNothing()
    {
        var alice = Online("alice", 1);
        var bob = Online("bob", 2, north: 5f);
        Assert.True(_ledger.Mint("alice", 1000, "start", 0, "test", out string why), why);

        string said = Assert.Single(Run(alice, "pay", "bob", "1"));

        Assert.Contains("too far", said);
        Assert.Equal(1000, _ledger.WalletBalance("alice"));
        Assert.Equal(0, _ledger.WalletBalance("bob"));
    }

    [Fact]
    public void PayRefusesMoreThanTheWalletHoldsAndMovesNothing()
    {
        var alice = Online("alice", 1);
        var bob = Online("bob", 2, north: 2f);
        Assert.True(_ledger.Mint("alice", 50, "start", 0, "test", out string why), why);

        Assert.Equal("There is not enough money.", Assert.Single(Run(alice, "pay", "bob", "1")));

        Assert.Equal(50, _ledger.WalletBalance("alice"));
        Assert.Equal(0, _ledger.WalletBalance("bob"));
    }

    [Fact]
    public void PayRefusesAnUnknownPlayerAndYourself()
    {
        var alice = Online("alice", 1);
        Assert.True(_ledger.Mint("alice", 1000, "start", 0, "test", out string why), why);

        Assert.Equal("nobody is not online.", Assert.Single(Run(alice, "pay", "nobody", "1")));
        Assert.Equal("You cannot pay yourself.", Assert.Single(Run(alice, "pay", "alice", "1")));
        Assert.Equal(1000, _ledger.WalletBalance("alice"));
    }

    [Fact]
    public void PayRefusesAnAmountThatIsNotMoney()
    {
        var alice = Online("alice", 1);
        var bob = Online("bob", 2, north: 2f);

        Assert.Equal("Say an amount in dollars and cents, such as 12.50.", Assert.Single(Run(alice, "pay", "bob", "lots")));
    }
}
