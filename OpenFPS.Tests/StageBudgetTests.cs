using System.Numerics;
using OpenFPS.Audio.Core;
using OpenFPS.Sound.Core.Engine;
using OpenFPS.Models;
using OpenFPS.Client.Core.Session;
using Xunit;

namespace OpenFPS.Tests;

public class StageBudgetTests
{
    [Fact]
    public void Off_is_the_identity_everywhere()
    {
        var b = new StageBudgets();
        Assert.False(b.On);
        Assert.Equal(1, b.PathsStride(0.001f, 1f));
        Assert.Equal(6, b.EchoesAllowed(6));
        Assert.Equal(16, b.LateCandidates(16));
        Assert.Equal(1, b.ReverbRefreshScale);
        b.Update(1000, 1000, 1000, 1000);
        Assert.Equal(0, b.PathsLevel);
        Assert.Equal(0, b.EchoesLevel);
        Assert.Equal(0, b.LateFieldLevel);
        Assert.Equal(0, b.ReverbLevel);
    }

    [Fact]
    public void A_quiet_place_hands_the_late_field_no_sources_at_any_level()
    {
        // The provider reads that many candidates: one more than it handed was an exception in every placement pass.
        var b = new StageBudgets { On = true };
        Assert.Equal(0, b.LateCandidates(0));
        Assert.Equal(1, b.LateCandidates(1));
        for (int i = 0; i < 8; i++) b.Update(0.90, 0.08, 0.12, 0.20);
        Assert.Equal(StageBudgets.LateFieldMaxLevel, b.LateFieldLevel);
        Assert.Equal(0, b.LateCandidates(0));
        Assert.Equal(1, b.LateCandidates(1));
    }

    [Fact]
    public void Quiet_sources_are_slowed_first_and_the_quietest_most()
    {
        var b = new StageBudgets { On = true };
        b.Update(0.60, 0.03, 0.05, 0.10);      // paths over its share (0.50): level 1
        Assert.Equal(1, b.PathsLevel);
        Assert.Equal(1, b.PathsStride(1f, 1f));          // loudest: base rate
        Assert.Equal(2, b.PathsStride(0.14f, 1f));       // 17 dB under: slowed at level 1
        Assert.Equal(2, b.PathsStride(0.10f, 1f));       // 20 dB under: 2x
        Assert.Equal(1, b.PathsStride(0.20f, 1f));       // 14 dB under: not yet

        b.Update(0.60, 0.03, 0.05, 0.10);      // level 2
        Assert.Equal(2, b.PathsLevel);
        Assert.Equal(2, b.PathsStride(0.20f, 1f));       // 14 dB under now slowed
        Assert.Equal(4, b.PathsStride(0.10f, 1f));       // 20 dB under slower again
        Assert.True(b.PathsStride(0.001f, 1f) >= b.PathsStride(0.01f, 1f));
    }

    [Fact]
    public void Each_system_sheds_by_its_own_significance_and_returns_when_under()
    {
        var b = new StageBudgets { On = true };
        b.Update(0.90, 0.08, 0.12, 0.20);
        Assert.Equal(1, b.PathsLevel);
        Assert.Equal(1, b.EchoesLevel);
        Assert.Equal(1, b.LateFieldLevel);
        Assert.Equal(1, b.ReverbLevel);
        Assert.Equal(5, b.EchoesAllowed(6));
        Assert.Equal(14, b.LateCandidates(16));
        Assert.Equal(2, b.ReverbRefreshScale);

        for (int i = 0; i < 6; i++) b.Update(0.90, 0.08, 0.12, 0.20);
        Assert.Equal(StageBudgets.PathsMaxLevel, b.PathsLevel);
        Assert.Equal(StageBudgets.EchoesMaxLevel, b.EchoesLevel);
        Assert.Equal(StageBudgets.LateFieldMaxLevel, b.LateFieldLevel);
        Assert.Equal(StageBudgets.ReverbMaxLevel, b.ReverbLevel);
        Assert.Equal(2, b.EchoesAllowed(6));
        Assert.Equal(8, b.LateCandidates(16));
        Assert.Equal(1, b.LateCandidates(3));
        Assert.Equal(4, b.ReverbRefreshScale);

        // Under the share by more than the band: one level back per report.
        b.Update(0.10, 0.01, 0.01, 0.01);
        Assert.Equal(StageBudgets.PathsMaxLevel - 1, b.PathsLevel);
        Assert.Equal(StageBudgets.ReverbMaxLevel - 1, b.ReverbLevel);

        // Inside the hysteresis band (40-105 % of the share): holds.
        b.Update(b.PathsShare * 0.90, b.EchoesShare * 0.90, b.LateFieldShare * 0.90, b.ReverbShare * 0.90);
        int held = b.PathsLevel;
        b.Update(b.PathsShare * 0.90, b.EchoesShare * 0.90, b.LateFieldShare * 0.90, b.ReverbShare * 0.90);
        Assert.Equal(held, b.PathsLevel);

        b.On = false;
        Assert.Equal(0, b.PathsLevel);
        Assert.Equal(1, b.ReverbRefreshScale);
        Assert.Equal(6, b.EchoesAllowed(6));
    }
    [Fact]
    public void The_engine_budget_sheds_only_quiet_engines_never_loud_or_own_car()
    {
        static OpenFPS.Audio.Fmod.FmodAudioProvider.ActiveSound Car(int id, float heard, bool interior = false)
        {
            var state = new OpenFPS.Audio.Fmod.EngineVoiceState(
                MachineRegistry.VehicleFor("i4_midsize"), 48000, id)
            { Detail = OpenFPS.Sound.Core.Engine.EngineDetail.Full, Interior = interior };
            return new OpenFPS.Audio.Fmod.FmodAudioProvider.ActiveSound
            {
                EntityId = id, SoundId = "engine:i4_midsize", EngineState = state, Heard = heard,
                Position = Vector3.Zero, FadeTarget = 1f,
            };
        }
        var loud = Car(1, 0.80f);
        var near = Car(2, 0.50f);        // 4.1 dB under: never shed
        var own = Car(3, 0.01f, true);   // player's car: never shed
        var between = Car(4, 0.32f);     // 8.0 dB under: in the 6-9 dB entry band, stays full
        var mid = Car(5, 0.24f);         // 10.5 dB under
        var quiet = Car(6, 0.19f);       // 12.5 dB under
        var quietest = Car(7, 0.16f);    // 14.0 dB under
        var far = Car(8, 0.05f);         // 24 dB under: already base-reduced
        var listed = new List<OpenFPS.Audio.Fmod.FmodAudioProvider.ActiveSound> { loud, near, own, between, mid, quiet, quietest, far };

        var b = new StageBudgets { On = true };
        b.Update(0, 0, 0, 0, 20, enginesBusy: 0.45); // over share by 12.5 %: one engine
        Assert.Equal(1, b.EnginesTabled);
        OpenFPS.Audio.Fmod.FmodAudioProvider.ChooseEngineDetail(listed, new Vector3(10, 1.6f, 0), reduceFar: true,
            trebles: null, budgets: b, tablesOn: true);
        Assert.Equal(EngineDetail.Reduced, quietest.EngineState!.Detail);
        Assert.True(quietest.BudgetTabled);
        Assert.Equal(EngineDetail.Full, quiet.EngineState!.Detail);
        Assert.Equal(EngineDetail.Full, mid.EngineState!.Detail);
        Assert.Equal(EngineDetail.Full, between.EngineState!.Detail);
        Assert.Equal(EngineDetail.Full, loud.EngineState!.Detail);
        Assert.Equal(EngineDetail.Full, near.EngineState!.Detail);
        Assert.Equal(EngineDetail.Full, own.EngineState!.Detail);
        Assert.Equal(EngineDetail.Reduced, far.EngineState!.Detail);
        Assert.False(far.BudgetTabled);

        b.Update(0, 0, 0, 0, 20, enginesBusy: 0.60); // far over: two more
        Assert.Equal(3, b.EnginesTabled);
        b.ClampEngines(2);
        Assert.Equal(2, b.EnginesTabled);
        b.Update(0, 0, 0, 0, 20, enginesBusy: 0.60);
        Assert.Equal(4, b.EnginesTabled);
        OpenFPS.Audio.Fmod.FmodAudioProvider.ChooseEngineDetail(listed, new Vector3(10, 1.6f, 0), reduceFar: true,
            trebles: null, budgets: b, tablesOn: true);
        Assert.Equal(EngineDetail.Reduced, quietest.EngineState.Detail);
        Assert.Equal(EngineDetail.Reduced, quiet.EngineState.Detail);
        Assert.Equal(EngineDetail.Reduced, mid.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, loud.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, near.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, own.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, between.EngineState.Detail);

        // Off again: the budget-tabled engines come back, the far one stays reduced by its own rule.
        b.On = false;
        OpenFPS.Audio.Fmod.FmodAudioProvider.ChooseEngineDetail(listed, new Vector3(10, 1.6f, 0), reduceFar: true,
            trebles: null, budgets: b, tablesOn: true);
        Assert.Equal(EngineDetail.Full, quietest.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, quiet.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, mid.EngineState.Detail);
        Assert.Equal(EngineDetail.Reduced, far.EngineState.Detail);
        Assert.All(listed, a => Assert.False(a.BudgetTabled));

        // Without the tables path the budget does not shed either.
        var b2 = new StageBudgets { On = true };
        b2.Update(0, 0, 0, 0, 20, enginesBusy: 0.60);
        OpenFPS.Audio.Fmod.FmodAudioProvider.ChooseEngineDetail(listed, new Vector3(10, 1.6f, 0), reduceFar: true,
            trebles: null, budgets: b2, tablesOn: false);
        Assert.Equal(EngineDetail.Full, mid.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, quiet.EngineState.Detail);
        Assert.Equal(EngineDetail.Full, quietest.EngineState.Detail);
    }
    [Fact]
    public void The_budgets_command_is_off_by_default_and_switches_the_world_lever()
    {
        var h = new ClientAudioHarness();
        Assert.False(h.Facade.Options.StageBudgets.On);
        Assert.Contains("Budgets off", ClientGameSession.StageBudgetsCommand(h.Facade, Array.Empty<string>()));
        Assert.Contains("Say /budgets on or /budgets off", ClientGameSession.StageBudgetsCommand(h.Facade, new[] { "maybe" }));
        Assert.Contains("Budgets on", ClientGameSession.StageBudgetsCommand(h.Facade, new[] { "on" }));
        Assert.True(h.Facade.Options.StageBudgets.On);
        Assert.Contains("Budgets off", ClientGameSession.StageBudgetsCommand(h.Facade, new[] { "off" }));
        Assert.False(h.Facade.Options.StageBudgets.On);
    }
}
