using System.Runtime.InteropServices;
using Serilog;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using OpenFPS.Server.Repositories;

namespace OpenFPS.Server;

public class Program
{
    /// <summary>Each server log file is capped at 10 MB and at most seven files are kept (about 70 MB).</summary>
    public const long LogFileSizeLimitBytes = 10 * 1024 * 1024;
    public const int LogFilesKept = 7;

    /// <summary>Exits 1 when the server dies of an error, so a service manager restarts it; 0 only when asked to stop.</summary>
    public static int Main(string[] args)
    {
        // Serilog first, so startup errors are captured; written off the tick (BackgroundLogSink).
        var writer = new LoggerConfiguration()
            .WriteTo.Console()
            .WriteTo.File("logs/server.log", rollingInterval: RollingInterval.Day,
                          rollOnFileSizeLimit: true, fileSizeLimitBytes: LogFileSizeLimitBytes,
                          retainedFileCountLimit: LogFilesKept)
            .CreateLogger();
        Log.Logger = new LoggerConfiguration()
            .WriteTo.Sink(new OpenFPS.Server.Core.BackgroundLogSink(writer))
            .CreateLogger();
        // A throw on another thread ends the process without reaching Main's catch: write what is queued first.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Fatal(e.ExceptionObject as Exception, "Unhandled exception; the server stops.");
            Log.CloseAndFlush();
        };
        OpenFPS.Geometry.PerfProbe.Enabled = System.Environment.GetEnvironmentVariable("OPENFPS_PROFILE") == "1";

        try
        {
            using var serviceProvider = ConfigureServices().BuildServiceProvider();
            var server = serviceProvider.GetRequiredService<GameServer>();

            // Ctrl-C and SIGTERM ask the loop to finish its tick and tear down in order; cancelled, because
            // the default kills the process with sockets open and SQLite mid-write.
            Console.CancelKeyPress += (_, e) =>
            {
                e.Cancel = true;
                Log.Information("Ctrl-C received; shutting down.");
                server.Stop();
            };
            using var sigterm = PosixSignalRegistration.Create(PosixSignal.SIGTERM, ctx =>
            {
                ctx.Cancel = true;
                Log.Information("SIGTERM received; shutting down.");
                server.Stop();
            });

            // --port brings a second server up beside a running one. --map picks the landing map; without
            // it the map claiming IsDefault is.
            int port = 33288;
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "--port" && int.TryParse(args[i + 1], out int p)) port = p;
                if (args[i] == "--map") server.RequestedMapId = args[i + 1];
            }
            server.Start(port);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[FATAL ERROR] Server stopped on an error: {ex}");
            Log.Fatal(ex, "Server stopped on an error.");
            return 1;
        }
        finally
        {
            Log.CloseAndFlush();
        }
    }

    private static IServiceCollection ConfigureServices()
    {
        var services = new ServiceCollection();

        services.AddDbContext<AppDbContext>(opts =>
            opts.UseSqlite("Data Source=openfps.db"),
            ServiceLifetime.Transient);

        services.AddSingleton<IUserRepository>(sp =>
        {
            var opts = sp.GetRequiredService<Microsoft.EntityFrameworkCore.DbContextOptions<AppDbContext>>();
            return new SqliteUserRepository(opts);
        });

        services.AddSingleton(sp =>
        {
            var opts = sp.GetRequiredService<Microsoft.EntityFrameworkCore.DbContextOptions<AppDbContext>>();
            return new MoneyLedger(opts);
        });

        services.AddSingleton<GameServer>();
        return services;
    }
}
