using System.Numerics;
using OpenFPS.Audio.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Client.Core;
using OpenFPS.Client.Core.Input;
using OpenFPS.Client.Core.Platform;
using OpenFPS.Client.Core.Session;
using OpenFPS.Client.Services;
using OpenFPS.Common;
using OpenFPS.Common.Components;
using OpenFPS.Common.Networking;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;
using OpenFPS.Sound.Core;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Environment;
using OpenFPS.Words;

namespace OpenFPS.Tests;

/// <summary>
/// Step 7 of the engineering audit, "finish weather, converge the heads": values written and never read.
/// The unassigned air-absorption multiplier became a tenfold absorption distance through the client's
/// max(0.1, m) guard, switching air absorption off game-wide; the heads' copies of the game logic had
/// drifted (the Linux client had no chat buffers, proximity announcements or voice key).
/// </summary>
public class WeatherAndConvergenceTests
{
    // ── The gust model ──────────────────────────────────────────────────────────────────────────
    // Gustiness is a scalar on the wire and a waveform at the listener: a two-second swell sampled at the
    // 1 Hz broadcast aliases into a stutter, so each head reads the gusts from WindField and only their
    // amplitude is sent. WindModel, the three sines the server's bullets felt, is gone (PHYSICS_BOUNDARY 16.7):
    // the field's determinism and its still air are WeatherWindTests' now, and the field has no shelter yet.

    [Fact]
    public void GustinessSwingsTheWindBothWaysWithoutReversingIt()
    {
        // 5 m/s east at the 10 m reference height, as gusty as the weather goes, read at one place for two hours.
        var weather = WindWeather.Steady(WindAir.FromBroadcast(new Vector3(5, 0, 0), 1f, 0, 0, 0));
        float min = float.MaxValue, max = float.MinValue;

        for (double t = 0; t < 7200; t += 0.5)
        {
            var felt = WindField.VelocityAt(weather, -375f, 10f, 195f, t);
            // A gust makes the wind stronger or weaker; it never blows the other way.
            Assert.True(felt.X > 0f, $"wind reversed at t={t}: {felt.X}");
            min = MathF.Min(min, felt.X);
            max = MathF.Max(max, felt.X);
        }

        Assert.True(max > 5f * 1.6f, $"gusts never swelled: peak {max} vs sustained 5");
        Assert.True(min < 5f * 0.5f, $"gusts never lulled: trough {min} vs sustained 5");
    }

    // ── The weather simulation ──────────────────────────────────────────────────────────────────

    /// <summary>Midsummer, mid-morning, so rain stays rain. Day 1, the default, is deep winter, where every
    /// front freezes into snow and the scenarios cannot be told apart.</summary>
    private const int MidsummerDay = 172;

    /// <summary>A system with the clock and the dice pinned, so the scenario is the only thing moving.</summary>
    private static WorldEnvironmentSystem NewPinnedSystem(int seed = 1234)
    {
        var env = new WorldEnvironmentSystem(new Random(seed)) { FrontProbabilityPerTick = 0 };
        env.SetDate(9f, MidsummerDay);
        return env;
    }

    /// <summary>Runs the sim to equilibrium under a pinned scenario and returns the settled state.</summary>
    private static WorldEnvironmentComponent Settle(WeatherType scenario, int seconds = 4000)
    {
        var env = NewPinnedSystem();
        env.SetScenario(scenario);
        for (int i = 0; i < seconds * 4; i++) env.Update(0.25f);
        return env.GetCurrentState();
    }

    [Fact]
    public void RainActuallyCoolsTheAir()
    {
        // The scenario temperature was computed and never read: rain left the temperature where it was.
        float clear = Settle(WeatherType.Clear).Temperature;
        float rain = Settle(WeatherType.Rain).Temperature;
        float storm = Settle(WeatherType.Storm).Temperature;

        Assert.True(rain < clear - 1.0f, $"rain did not cool the air: clear {clear}, rain {rain}");
        Assert.True(storm < rain, $"a storm should be colder than rain: storm {storm}, rain {rain}");
    }

    [Fact]
    public void RepeatedFrontsDoNotCompoundTheCooling()
    {
        // `_targetTemp -= 2.0f` accumulated, so two rain fronts cooled the world by four degrees for good.
        // Both systems run the same ticks from the same clock; only the number of fronts differs.
        const int Ticks = 16000;

        var once = NewPinnedSystem(seed: 7);
        once.SetScenario(WeatherType.Rain);
        for (int i = 0; i < Ticks; i++) once.Update(0.25f);

        var repeatedly = NewPinnedSystem(seed: 7);
        for (int block = 0; block < 8; block++)
        {
            repeatedly.SetScenario(WeatherType.Rain);
            for (int i = 0; i < Ticks / 8; i++) repeatedly.Update(0.25f);
        }

        Assert.Equal(once.GetCurrentState().Temperature, repeatedly.GetCurrentState().Temperature, 2);
    }

    [Fact]
    public void SnowHoldsTheAirBelowFreezing()
    {
        // Even at midsummer the snow scenario caps the air below freezing, so "snow" cannot fall into a 30 degree
        // afternoon.
        var snow = Settle(WeatherType.Snow);
        Assert.True(snow.Temperature < 0f, $"snow settled above freezing at {snow.Temperature} C");
        Assert.True(snow.PrecipitationIntensity > 0.3f);
    }

    [Fact]
    public void RainTurnsToSnowWhenTheAirFreezes()
    {
        // Day 1 is deep winter, where the seasonal curve alone takes the air below zero.
        var env = new WorldEnvironmentSystem(new Random(3)) { FrontProbabilityPerTick = 0 };
        env.SetDate(3f, 1);
        env.SetScenario(WeatherType.Rain);
        Assert.Equal(WeatherType.Rain, env.CurrentScenario);

        for (int i = 0; i < 4000; i++) env.Update(0.25f);

        Assert.Equal(WeatherType.Snow, env.CurrentScenario);
        Assert.True(env.GetCurrentState().Temperature < 0f);
    }

    [Fact]
    public void GustinessFadesInsteadOfSnapping()
    {
        // Gustiness assigned straight onto the state took a front from calm to a gale in one tick; it travels
        // with its wind.
        var env = NewPinnedSystem(seed: 99);
        env.SetScenario(WeatherType.Clear);
        for (int i = 0; i < 8000; i++) env.Update(0.25f);
        float calm = env.GetCurrentState().WindGustiness;

        env.SetScenario(WeatherType.Storm);
        env.Update(0.25f);
        float oneTickLater = env.GetCurrentState().WindGustiness;
        Assert.True(oneTickLater - calm < 0.05f, $"gustiness jumped {calm} -> {oneTickLater} in one tick");

        for (int i = 0; i < 8000; i++) env.Update(0.25f);
        Assert.True(env.GetCurrentState().WindGustiness > 0.7f, "gustiness never reached the storm's target");
    }

    [Fact]
    public void MapAtmosphereOverlaysTheGlobalWeather()
    {
        var env = NewPinnedSystem(seed: 5);
        for (int i = 0; i < 400; i++) env.Update(0.25f);

        var global = env.GetCurrentState();
        var mountain = env.GetStateForMap(new MapAtmosphere(
            Temperature: WorldEnvironmentSystem.BaselineTemperature - 10f,
            Humidity: WorldEnvironmentSystem.BaselineHumidity + 0.2f,
            AirPressure: 700f,
            AirAbsorptionMultiplier: 2.5f));

        // Air pressure and the absorption multiplier belong to the place and are taken as authored.
        Assert.Equal(700f, mountain.AirPressure);
        Assert.Equal(2.5f, mountain.AirAbsorptionMultiplier);
        // Temperature and humidity are biases from the baseline: a map authored ten degrees colder stays ten
        // degrees colder than the season.
        Assert.Equal(global.Temperature - 10f, mountain.Temperature, 3);
        Assert.Equal(global.Humidity + 0.2f, mountain.Humidity, 3);

        var plain = env.GetStateForMap(MapAtmosphere.Default);
        Assert.Equal(global.Temperature, plain.Temperature, 4);
        Assert.Equal(global.Humidity, plain.Humidity, 4);
    }

    /// <summary>The city's air: authored 22 °C over the baseline so the winter calendar does not freeze it.</summary>
    private static readonly MapAtmosphere WarmCity = new(
        Temperature: WorldEnvironmentSystem.BaselineTemperature + 22f,
        Humidity: WorldEnvironmentSystem.BaselineHumidity,
        AirPressure: WorldEnvironmentSystem.SeaLevelPressureMb,
        AirAbsorptionMultiplier: 1f);

    [Fact]
    public void A_snow_front_brings_a_warm_maps_air_under_freezing_and_lets_it_go_when_it_clears()
    {
        // Cody, 2026-12-22: /weather snow on the city said 45 °F; the front's ceiling held the world's air under
        // freezing, and the city's own 22 °C went on top of it.
        var env = NewPinnedSystem(seed: 5);
        for (int i = 0; i < 400; i++) env.Update(0.25f);
        float before = env.GetStateForMap(WarmCity).Temperature;
        Assert.True(before > 0f, $"the city starts warm ({before:F1} °C)");

        env.PinScenario(WeatherType.Snow);
        env.Update(1f / 30f);
        float first = env.GetStateForMap(WarmCity).Temperature;
        Assert.True(first > 0f, "the air cooled at once, not over the front's arrival");
        for (int i = 0; i < 60 * 30; i++) env.Update(1f / 30f);
        Assert.True(env.GetStateForMap(WarmCity).Temperature <= -0.9f, $"the city's air under snow: {env.GetStateForMap(WarmCity).Temperature:F2} °C");
        Assert.True(env.GetStateForMap(MapAtmosphere.Default).Temperature <= -0.9f);

        env.PinScenario(WeatherType.Clear);
        for (int i = 0; i < 60 * 30; i++) env.Update(1f / 30f);
        Assert.True(env.GetStateForMap(WarmCity).Temperature > 0f, "the city stayed frozen after the snow cleared");
    }

    [Fact]
    public void The_air_set_by_hand_is_every_maps_until_auto()
    {
        var env = NewPinnedSystem(seed: 5);
        for (int i = 0; i < 400; i++) env.Update(0.25f);
        env.PinTemperature(-4f);
        env.Update(0.25f);
        Assert.Equal(-4f, env.GetStateForMap(WarmCity).Temperature);
        Assert.Equal(-4f, env.GetStateForMap(MapAtmosphere.Default).Temperature);
        Assert.True(env.Pinned);
        Assert.Equal(-4f, env.HeldTemperature);

        env.Unpin();
        Assert.Null(env.HeldTemperature);
        for (int i = 0; i < 400; i++) env.Update(0.25f);
        Assert.True(env.GetStateForMap(WarmCity).Temperature > 0f);
    }

    [Fact]
    public void Held_rain_takes_a_cold_pin_as_snow_at_the_same_rate()
    {
        var env = NewPinnedSystem(seed: 5);
        env.PinPrecipitation(new Precipitation(PrecipitationKind.Rain, 12f));
        Assert.Equal(PrecipitationKind.Rain, env.HeldPrecipitation!.Value.Kind);

        env.PinTemperature(-4f);
        Assert.Equal(PrecipitationKind.Snow, env.HeldPrecipitation!.Value.Kind);
        Assert.Equal(12f, env.HeldPrecipitation!.Value.RateMmPerHour);
        Assert.Equal(WeatherType.Snow, env.CurrentScenario);
    }

    [Fact]
    public void Held_snow_takes_a_warm_pin_as_rain_at_the_same_rate()
    {
        var env = NewPinnedSystem(seed: 5);
        env.PinPrecipitation(new Precipitation(PrecipitationKind.Snow, 4f));
        Assert.Equal(PrecipitationKind.Snow, env.HeldPrecipitation!.Value.Kind);

        env.PinTemperature(10f);
        Assert.Equal(PrecipitationKind.Rain, env.HeldPrecipitation!.Value.Kind);
        Assert.Equal(4f, env.HeldPrecipitation!.Value.RateMmPerHour);
        Assert.Equal(WeatherType.Rain, env.CurrentScenario);
    }

    [Fact]
    public void Held_storm_rain_turns_to_snow_in_held_cold_air()
    {
        var env = NewPinnedSystem(seed: 5);
        env.PinScenario(WeatherType.Storm);
        Assert.Equal(PrecipitationKind.Rain, env.HeldPrecipitation!.Value.Kind);
        float rate = env.HeldPrecipitation!.Value.RateMmPerHour;

        env.PinTemperature(-4f);
        Assert.Equal(PrecipitationKind.Snow, env.HeldPrecipitation!.Value.Kind);
        Assert.Equal(rate, env.HeldPrecipitation!.Value.RateMmPerHour);
        Assert.Equal(WeatherType.Snow, env.CurrentScenario);
    }

    [Fact]
    public void Cold_air_then_rain_gives_snow_and_warm_air_then_snow_gives_rain()
    {
        var env = NewPinnedSystem(seed: 5);
        env.PinTemperature(-4f);
        env.PinPrecipitation(new Precipitation(PrecipitationKind.Rain, 12f));
        Assert.Equal(PrecipitationKind.Snow, env.HeldPrecipitation!.Value.Kind);
        Assert.Equal(12f, env.HeldPrecipitation!.Value.RateMmPerHour);
        Assert.Equal(WeatherType.Snow, env.CurrentScenario);

        env.PinScenario(WeatherType.Rain);
        Assert.Equal(PrecipitationKind.Snow, env.HeldPrecipitation!.Value.Kind);
        Assert.Equal(WeatherType.Snow, env.CurrentScenario);

        env.PinTemperature(10f);
        env.PinScenario(WeatherType.Snow);
        Assert.Equal(PrecipitationKind.Rain, env.HeldPrecipitation!.Value.Kind);
        Assert.Equal(WeatherType.Rain, env.CurrentScenario);
    }

    [Theory]
    [InlineData(PrecipitationKind.FreezingRain)]
    [InlineData(PrecipitationKind.Sleet)]
    [InlineData(PrecipitationKind.Hail)]
    public void Named_kinds_stay_as_asked_whatever_the_held_air(PrecipitationKind kind)
    {
        var env = NewPinnedSystem(seed: 5);
        env.PinTemperature(-4f);
        env.PinPrecipitation(new Precipitation(kind, 3f));
        Assert.Equal(kind, env.HeldPrecipitation!.Value.Kind);

        env.PinTemperature(10f);
        Assert.Equal(kind, env.HeldPrecipitation!.Value.Kind);

        env.PinTemperature(-4f);
        Assert.Equal(kind, env.HeldPrecipitation!.Value.Kind);
    }

    [Fact]
    public void Unpin_lets_the_held_air_and_phase_go()
    {
        var env = NewPinnedSystem(seed: 5);
        env.PinPrecipitation(new Precipitation(PrecipitationKind.Rain, 12f));
        env.PinTemperature(-4f);
        Assert.Equal(PrecipitationKind.Snow, env.HeldPrecipitation!.Value.Kind);

        env.Unpin();
        Assert.Null(env.HeldPrecipitation);
        Assert.Null(env.HeldTemperature);
        Assert.False(env.Pinned);

        env.FrontProbabilityPerTick = 0;
        env.SetScenario(WeatherType.Clear);
        for (int i = 0; i < 4000; i++) env.Update(0.25f);
        var state = env.GetCurrentState();
        Assert.True(state.Temperature >= Rainfall.SnowBelowCelsius, $"the air stayed cold at {state.Temperature} C");
        env.SetScenario(WeatherType.Rain);
        for (int i = 0; i < 4000; i++) env.Update(0.25f);
        Assert.Equal(PrecipitationKind.Rain, env.PrecipitationFor(env.GetCurrentState()).Kind);
    }

    [Theory]
    [InlineData("25", UnitSystem.US, -3.89f)]
    [InlineData("-4", UnitSystem.Metric, -4f)]
    [InlineData("-4c", UnitSystem.US, -4f)]
    [InlineData("77 degrees fahrenheit", UnitSystem.Metric, 25f)]
    [InlineData("32 F", UnitSystem.Metric, 0f)]
    public void The_temperature_is_read_in_the_players_degrees_unless_it_says(string typed, UnitSystem units, float celsius)
    {
        Assert.True(OpenFPS.Server.Core.CommandHandler.TryParseTemperature(typed.Split(' '), units, out float read, out _));
        Assert.Equal(celsius, read, 2);
    }

    [Theory]
    [InlineData("warm")]
    [InlineData("200")]
    [InlineData("")]
    public void A_temperature_out_of_reach_or_not_a_number_is_refused(string typed)
    {
        Assert.False(OpenFPS.Server.Core.CommandHandler.TryParseTemperature(typed.Split(' ', StringSplitOptions.RemoveEmptyEntries), UnitSystem.US, out _, out string error));
        Assert.NotEmpty(error);
    }

    // ── Units at the map boundary ───────────────────────────────────────────────────────────────

    [Fact]
    public void AirPressureAuthoredInAtmospheresIsCaughtAndCorrected()
    {
        // The shipped default was 1.0 (atmospheres) where every consumer reads millibars: every map was authored
        // as near-vacuum.
        var data = new MapData { Id = "thin-air", AirPressure = 1.0f };
        MapRepository.NormalizeAtmosphere(data, "thin-air.json");
        Assert.Equal(1013.25f, data.AirPressure, 2);

        // A real altitude is left alone.
        var high = new MapData { Id = "mountain", AirPressure = 700f };
        MapRepository.NormalizeAtmosphere(high, "mountain.json");
        Assert.Equal(700f, high.AirPressure);
    }

    [Fact]
    public void AnUnusableAirAbsorptionMultiplierBecomesNeutral()
    {
        var data = new MapData { Id = "zeroed", AirAbsorptionMultiplier = 0f, Humidity = 4f };
        MapRepository.NormalizeAtmosphere(data, "zeroed.json");
        Assert.Equal(1.0f, data.AirAbsorptionMultiplier);
        Assert.Equal(1.0f, data.Humidity);
    }

    // ── The client's end of the wire ────────────────────────────────────────────────────────────

    [Fact]
    public void ManifestAtmosphereAppliesBeforeTheFirstWorldStateUpdate()
    {
        // The broadcast comes once a second; without the manifest's atmosphere the first second in a map was heard
        // through the defaults, and the authored air never applied.
        var world = new ClientWorldState();
        world.ApplyManifestAtmosphere(new MapManifest
        {
            Temperature = -8f,
            Humidity = 0.85f,
            AirPressure = 720f,
            AirAbsorptionMultiplier = 3.0f
        });

        var snap = world.GetSnapshot();
        Assert.Equal(-8f, snap.Temperature);
        Assert.Equal(0.85f, snap.Humidity, 4);
        Assert.Equal(720f, snap.AirPressure);
        Assert.Equal(3.0f, snap.AirAbsorptionMultiplier);
    }

    [Fact]
    public void AnUnsetAirAbsorptionMultiplierNeverReachesTheAcoustics()
    {
        // BroadcastEnvironment never assigned the multiplier, so it arrived as 0 and the guard multiplied the
        // absorption distance by ten. The guard substitutes the neutral value at both ends.
        var world = new ClientWorldState();
        world.UpdateAtmosphere(new WorldStateUpdate { AirPressure = 1013.25f, AirAbsorptionMultiplier = 0f });
        Assert.Equal(1.0f, world.GetSnapshot().AirAbsorptionMultiplier);

        // A server sending nonsense must not be able to switch the acoustics off from a distance.
        world.UpdateAtmosphere(new WorldStateUpdate { AirPressure = 1.0f, AirAbsorptionMultiplier = 1f });
        Assert.Equal(1013.25f, world.GetSnapshot().AirPressure, 2);
    }

    [Fact]
    public void AirAbsorptionRespondsToTheWeatherItIsGiven()
    {
        var acoustics = new SpatialAcoustics();
        var listener = new Vector3(0, 1.7f, 0);
        var source = new Vector3(0, 1.7f, 120);

        // ISO 9613-1 at 8 kHz: dry air takes more than damp (77 against 61 dB/km at 25 C), and at the same
        // relative humidity cold air takes less (21 against 87 dB/km): it holds so little water.
        float humid = AirAbsorptionFor(acoustics, listener, source, humidity: 0.95f, temperature: 25f, multiplier: 1f);
        float dry = AirAbsorptionFor(acoustics, listener, source, humidity: 0.05f, temperature: 25f, multiplier: 1f);
        Assert.True(dry > humid, $"dry air should take more of the top: dry {dry}, humid {humid}");

        float cold = AirAbsorptionFor(acoustics, listener, source, humidity: 0.5f, temperature: -20f, multiplier: 1f);
        float warm = AirAbsorptionFor(acoustics, listener, source, humidity: 0.5f, temperature: 25f, multiplier: 1f);
        Assert.True(cold < warm, $"cold air at 50% should take less of the top: cold {cold}, warm {warm}");

        // Heavier authored absorption is applied; none authored (0) answers as 1, not a tenth.
        float neutral = AirAbsorptionFor(acoustics, listener, source, 0.5f, 20f, multiplier: 1f);
        float unset = AirAbsorptionFor(acoustics, listener, source, 0.5f, 20f, multiplier: 0f);
        float heavy = AirAbsorptionFor(acoustics, listener, source, 0.5f, 20f, multiplier: 4f);
        Assert.Equal(neutral, unset, 5);
        Assert.True(heavy > neutral, $"the map's multiplier did nothing: heavy {heavy}, neutral {neutral}");
    }

    private static float AirAbsorptionFor(
        SpatialAcoustics acoustics, Vector3 listener, Vector3 source,
        float humidity, float temperature, float multiplier)
    {
        var world = new WorldSnapshot
        {
            Humidity = humidity,
            Temperature = temperature,
            AirPressure = 1013.25f,
            AirAbsorptionMultiplier = multiplier
        };
        return acoustics.CalculateAcousticPath(world, entityId: 1, listener, source).AirHighDb;
    }

    // ── Temperature reaches the mix ─────────────────────────────────────────────────────────────

    [Fact]
    public void SpeedOfSoundTracksTemperature()
    {
        Assert.Equal(343.2f, AudioPhysics.SpeedOfSoundAt(20f), 1);
        Assert.Equal(331.3f, AudioPhysics.SpeedOfSoundAt(0f), 1);
        Assert.True(AudioPhysics.SpeedOfSoundAt(-20f) < AudioPhysics.SpeedOfSoundAt(35f));
        // One air: the mix's speed is the ballistics'.
        Assert.Equal(new Air(12f, 1008f).SpeedOfSound, AudioPhysics.SpeedOfSoundAt(12f));

        // Clamped: a temperature off the end of the weather is taken as its edge.
        Assert.Equal(AudioPhysics.SpeedOfSoundAt(60f), AudioPhysics.SpeedOfSoundAt(500f));
    }

    [Fact]
    public void ColderAirFlattensTheDopplerShift()
    {
        // A source closing on the listener at 30 m/s.
        var listener = new Vector3(0, 0, 0);
        var source = new Vector3(0, 0, 50);
        var closing = new Vector3(0, 0, -30);

        float summer = AudioPhysics.DopplerFactor(listener, Vector3.Zero, source, closing,
            speedOfSound: AudioPhysics.SpeedOfSoundAt(35f));
        float winter = AudioPhysics.DopplerFactor(listener, Vector3.Zero, source, closing,
            speedOfSound: AudioPhysics.SpeedOfSoundAt(-20f));

        Assert.True(summer > 1f && winter > 1f, "a closing source should pitch up in both seasons");
        Assert.True(winter > summer, "a slower speed of sound should produce a LARGER shift for the same speed");
    }

    // ── One session class, driven by a fake head ────────────────────────────────────────────────
    // A head is a speech backend, a shell, a microphone and a key map; everything below goes through those
    // four seams, with no WinForms and no GTK.

    private sealed class FakeSpeech : ISpeechOutput
    {
        public readonly List<string> Spoken = new();
        public string BackendName => "fake";
        public bool Initialize() => true;
        public void Speak(string text, bool interrupt = true) => Spoken.Add(text);
        public void Interrupt() { }
        public void Dispose() { }
        public bool Said(string fragment) => Spoken.Any(s => s.Contains(fragment, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class FakeShell : IClientShell
    {
        public readonly List<string> Loading = new();
        public int EnterGameCalls;
        public int ConsoleOpens;
        public int GameMenuRequests;
        public bool IsGameInputActive { get; set; } = true;
        public event Action<string>? CommandEntered;

        public void ShowLoading(string status, bool speak = true) => Loading.Add(status);
        public void UpdateLoadingStatus(string text, int percent) => Loading.Add($"{text} ({percent})");
        public void EnterGame() => EnterGameCalls++;
        public void OpenCommandConsole() => ConsoleOpens++;
        public void ShowGameMenu(Action<GameMenuChoice> chosen) => GameMenuRequests++;
        public void ReturnToMenu() { }
        public void Quit() { }
        public void TypeCommand(string text) => CommandEntered?.Invoke(text);
    }

    private static (ClientGameSession Session, FakeSpeech Speech, FakeShell Shell) NewSession()
    {
        AcousticRegistry.Initialize();
        var speech = new FakeSpeech();
        var shell = new FakeShell();
        var session = new ClientGameSession(
            new ClientNetworkService(), speech, shell, new AudioEngineFacade(),
            microphone: new NullMicrophoneCapture("no microphone here"),
            enableAudio: false);
        return (session, speech, shell);
    }

    [Fact]
    public void TheSessionRunsTheWholeJoinHandshakeThroughTheShell()
    {
        var (session, speech, shell) = NewSession();

        session.HandleMessage(new LoginResponse { Success = true, Username = "cody" });
        Assert.Contains("Logging in...", shell.Loading);

        session.HandleMessage(new MapManifest
        {
            MapName = "default",
            ExpectedEntityCount = 0,
            Temperature = 4f,
            AirPressure = 1013.25f,
            AirAbsorptionMultiplier = 2f
        });
        // The manifest's atmosphere applied on arrival, not a second later.
        Assert.Equal(4f, session.World.GetSnapshot().Temperature);

        Assert.False(session.IsInGame);
        session.HandleMessage(new PlayerSpawned { EntityId = 42 });

        Assert.True(session.IsInGame);
        Assert.Equal(42, session.OwnEntityId);
        Assert.Equal(1, shell.EnterGameCalls);
        // Where you are is said once the body is placed. This map has no zones, and "at outside" names nothing,
        // so the map alone is said, once.
        Assert.False(speech.Said("You're in"));
        Thread.Sleep(300);
        session.ContinuousUpdate();
        Assert.Equal("You're in default.", Assert.Single(speech.Spoken));
        session.ContinuousUpdate();
        Assert.Single(speech.Spoken);
    }

    [Theory]
    [InlineData("city", "sidewalk", "You're in city, at sidewalk.")]
    [InlineData("city", "", "You're in city.")]
    [InlineData("city", null, "You're in city.")]
    public void TheArrivalLineNamesTheMapAndTheZone(string map, string? zone, string expected) =>
        Assert.Equal(expected, ClientGameSession.ArrivalLine(map, zone));

    [Fact]
    public void GameplayBindingsFireOnceOnPressAndOnlyWhenTheShellSaysInputIsLive()
    {
        var (session, speech, shell) = NewSession();
        session.HandleMessage(new PlayerSpawned { EntityId = 7 });
        speech.Spoken.Clear();

        // A held key is acted on once, not once per tick.
        session.Input.SetKey(GameKey.F, true);
        session.SimStep(1f / 30f);
        session.SimStep(1f / 30f);
        session.SimStep(1f / 30f);
        Assert.Equal(1, speech.Spoken.Count(s => s == session.PlayerState.GetCompassDirection()));

        // With a modal console open, gameplay bindings must not fire...
        session.Input.SetKey(GameKey.F, false);
        shell.IsGameInputActive = false;
        session.Input.SetKey(GameKey.F, true);
        session.SimStep(1f / 30f);
        Assert.Equal(1, speech.Spoken.Count(s => s == session.PlayerState.GetCompassDirection()));

        // ...but the global ones still do, so the player can always get out.
        session.Input.SetKey(GameKey.Escape, true);
        session.SimStep(1f / 30f);
        Assert.Equal(1, shell.GameMenuRequests);
    }

    [Fact]
    public void TheConsoleKeyOpensTheShellsConsoleOnBothHeads()
    {
        var (session, _, shell) = NewSession();
        session.HandleMessage(new PlayerSpawned { EntityId = 9 });

        session.Input.SetKey(GameKey.Slash, true);
        session.SimStep(1f / 30f);
        Assert.Equal(1, shell.ConsoleOpens);

        session.Input.SetKey(GameKey.NumpadDivide, true);
        session.SimStep(1f / 30f);
        Assert.Equal(2, shell.ConsoleOpens);
    }

    [Fact]
    public void AMissingMicrophoneIsSaidOutLoudRatherThanFakingATransmission()
    {
        var (session, speech, _) = NewSession();
        session.HandleMessage(new PlayerSpawned { EntityId = 11 });
        speech.Spoken.Clear();

        session.Input.SetKey(GameKey.V, true);
        session.SimStep(1f / 30f);

        Assert.True(speech.Said("no microphone here"));
    }

    [Fact]
    public void ChatArrivesInBuffersOnEveryHead()
    {
        // The GTK head spoke incoming chat and kept none: the buffers were typed on the Windows head's TTS.
        var (session, speech, _) = NewSession();
        session.HandleMessage(new PlayerSpawned { EntityId = 3 });

        session.HandleMessage(new ChatMessage { Sender = "ada", Text = "over here" });
        Assert.True(speech.Said("ada: over here"));

        speech.Spoken.Clear();
        session.Input.SetKey(GameKey.BracketLeft, true);
        session.SimStep(1f / 30f);
        Assert.True(speech.Said("over here"), "the chat scrollback did not read back the message");
    }

    [Fact]
    public void ConsoleTextIsRoutedAsACommandOrAsChat()
    {
        var (session, _, shell) = NewSession();
        // With no server peer these are dropped, but the parse used to live only in the Windows head.
        shell.TypeCommand("/say hello there");
        shell.TypeCommand("just chatting");
        // No exception, and the shell's event reaches the session: the seam under test.
        session.HandleCommandEntered("/inv");
    }

    // ── The shared input plumbing ───────────────────────────────────────────────────────────────

    [Fact]
    public void TheInputBufferReportsAPressOnceAndAHoldForever()
    {
        var buffer = new InputStateBuffer();
        buffer.SetKey(GameKey.W, true);

        var first = buffer.GetSnapshot();
        Assert.Contains(GameKey.W, first.Held);
        Assert.Contains(GameKey.W, first.JustPressed);

        var second = buffer.GetSnapshot();
        Assert.Contains(GameKey.W, second.Held);
        Assert.DoesNotContain(GameKey.W, second.JustPressed);

        buffer.SetKey(GameKey.W, false);
        Assert.DoesNotContain(GameKey.W, buffer.GetSnapshot().Held);
    }

    [Fact]
    public void ClearingTheBufferUnsticksAnAltTabbedModifier()
    {
        // Alt+Tab's Alt goes down while focused and up while not, leaving Alt held, and a held modifier
        // suppresses movement.
        var buffer = new InputStateBuffer();
        buffer.SetKey(GameKey.AltLeft, true);
        Assert.True(InputStateBuffer.HasModifier(buffer.GetHeldSnapshot()));

        buffer.Clear();
        Assert.False(InputStateBuffer.HasModifier(buffer.GetHeldSnapshot()));
    }

    [Fact]
    public void BindingsResolveTheirContextThenFallBackToGlobal()
    {
        var mapper = new InputCommandMapper();
        int gameplay = 0, global = 0;

        mapper.Bind(InputContext.Gameplay, GameKey.E, () => gameplay++);
        mapper.Bind(GameKey.F5, () => global++);

        Assert.True(mapper.Execute(InputContext.Gameplay, GameKey.E));
        Assert.Equal(1, gameplay);

        // A gameplay-only binding does not fire while a text entry has focus.
        Assert.False(mapper.Execute(InputContext.UI, GameKey.E));
        Assert.Equal(1, gameplay);

        // A global binding fires from either.
        Assert.True(mapper.Execute(InputContext.Gameplay, GameKey.F5));
        Assert.True(mapper.Execute(InputContext.UI, GameKey.F5));
        Assert.Equal(2, global);

        // Rebinding replaces rather than stacks.
        mapper.Bind(InputContext.Gameplay, GameKey.E, () => gameplay += 10);
        mapper.Execute(InputContext.Gameplay, GameKey.E);
        Assert.Equal(11, gameplay);
    }

    // ── The dead code is gone ───────────────────────────────────────────────────────────────────

    [Fact]
    public void SoundMappingServiceOnlyResolvesPaths()
    {
        // It once also built emitters of its own (PlayPhysicalInteraction, PlayUiSound, PlayReflection) with
        // values drifted from ClientAudioSystem's, and nothing called them.
        var methods = typeof(SoundMappingService).GetMethods(
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.DeclaredOnly).Select(m => m.Name).ToList();

        Assert.DoesNotContain("PlayPhysicalInteraction", methods);
        Assert.DoesNotContain("PlayUiSound", methods);
        Assert.DoesNotContain("PlayReflection", methods);
        Assert.Contains("ResolvePath", methods);
        Assert.Contains("GetImpactSoundId", methods);

        // And the Windows head's three-argument constructor is gone with it.
        Assert.Single(typeof(SoundMappingService).GetConstructors());
    }

    [Fact]
    public void NeitherHeadCarriesItsOwnSessionClassAnyMore()
    {
        // If a head grows its own session logic back, this fails: there is one.
        var core = typeof(ClientGameSession).Assembly;
        Assert.Single(core.GetTypes(), t => t.Name.EndsWith("GameSession") && !t.IsNested);
        Assert.DoesNotContain(core.GetTypes(), t => t.Name == "ClientSimulationSystem");
    }
}
