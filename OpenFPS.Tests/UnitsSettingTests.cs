using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Session;
using OpenFPS.Common;
using OpenFPS.Server.Core;

namespace OpenFPS.Tests;

/// <summary>The player's units as a setting: the file's word, the live switch, and the client's and
/// server's /units (Cody, 2026-11-17). The file says US; the live switch and the server's session say
/// Metric until the file is applied or a client says otherwise, so tests and stored replays keep their
/// words.</summary>
public class UnitsSettingTests
{
    [Fact]
    public void TheFileIsUsByDefaultAndTheLiveSwitchIsMetricUntilApplied()
    {
        Assert.Equal("US", new ClientSettings().Units);

        var was = NavigationAids.Units;
        try
        {
            Assert.Equal(UnitSystem.Metric, was);
            var settings = new ClientSettings { Units = "Metric" };
            settings.ApplyNavigationAids();
            Assert.Equal(UnitSystem.Metric, NavigationAids.Units);
            settings.Units = "us";
            settings.ApplyNavigationAids();
            Assert.Equal(UnitSystem.US, NavigationAids.Units);
        }
        finally { NavigationAids.Units = was; }
    }

    [Fact]
    public void TheChoiceIsSavedAndLoadedAndAFileFromBeforeGetsUs()
    {
        string dir = Path.Combine(Path.GetTempPath(), "openfps-units-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "client.json");
        var was = NavigationAids.Units;
        try
        {
            NavigationAids.Units = UnitSystem.Metric;
            new ClientSettings().Save(path);
            Assert.Equal("Metric", ClientSettings.Load(path).Units);

            NavigationAids.Units = UnitSystem.US;
            new ClientSettings().Save(path);
            Assert.Equal("US", ClientSettings.Load(path).Units);

            File.WriteAllText(path, "{ \"UiSounds\": true }");
            var old = ClientSettings.Load(path);
            Assert.Equal("US", old.Units);
            old.ApplyNavigationAids();
            Assert.Equal(UnitSystem.US, NavigationAids.Units);

            File.WriteAllText(path, "{ \"Units\": \"metric\" }");
            var named = ClientSettings.Load(path);
            named.ApplyNavigationAids();
            Assert.Equal(UnitSystem.Metric, NavigationAids.Units);
        }
        finally
        {
            NavigationAids.Units = was;
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void TheClientsUnitsCommandSetsSavesAndSends()
    {
        var was = NavigationAids.Units;
        try
        {
            int saved = 0;
            Assert.Null(ClientGameSession.UnitsCommand(new[] { "metric" }, out var send, () => saved++));
            Assert.Equal(UnitSystem.Metric, NavigationAids.Units);
            Assert.Equal(1, saved);
            Assert.Equal("units", send!.Command);
            Assert.Equal(new[] { "metric" }, send.Args);

            Assert.Null(ClientGameSession.UnitsCommand(new[] { "us" }, out send, () => saved++));
            Assert.Equal(UnitSystem.US, NavigationAids.Units);
            Assert.Equal(2, saved);
            Assert.Equal(new[] { "us" }, send!.Args);

            Assert.Null(ClientGameSession.UnitsCommand(Array.Empty<string>(), out send, () => saved++));
            Assert.Equal(2, saved);
            Assert.Equal(new[] { "us" }, send!.Args);

            Assert.Equal("Say /units us or /units metric.",
                         ClientGameSession.UnitsCommand(new[] { "yards" }, out _, () => saved++));
            Assert.Equal(2, saved);
        }
        finally { NavigationAids.Units = was; }
    }

    [Fact]
    public void TheServersUnitsCommandSetsTheSessionAndSaysWhich()
    {
        var session = new UserSession();
        Assert.Equal(UnitSystem.Metric, session.Units);
        Assert.Equal("Units: Metric, metres, kilometres, kilometres an hour and degrees Celsius.",
                     CommandHandler.UnitsCommand(session, Array.Empty<string>()));
        Assert.Equal("Units: US, feet, miles, miles an hour and degrees Fahrenheit.",
                     CommandHandler.UnitsCommand(session, new[] { "us", "quiet" }));
        Assert.Equal(UnitSystem.US, session.Units);
        Assert.Equal("Units: Metric, metres, kilometres, kilometres an hour and degrees Celsius.",
                     CommandHandler.UnitsCommand(session, new[] { "metric" }));
        Assert.Equal(UnitSystem.Metric, session.Units);
        Assert.Equal("Say /units us or /units metric.", CommandHandler.UnitsCommand(session, new[] { "yards" }));
    }
}
