using OpenFPS.Models;
using OpenFPS.Sound;
using OpenFPS.Sound.Core.Engine;

namespace OpenFPS.Tests;

/// <summary>
/// Far engines' tables kept on disk (EngineTables.Folder, 2026-12-11): a model is recorded once, not every run. What is
/// read back must be what was written, a file must never be read for another model or recording, and a kept table must
/// be ready without being recorded again.
/// </summary>
public class EngineTableCacheTests
{
    private const int Rate = 48000;

    private static EngineTable Coarse(EngineProfile e)
        => EngineTable.Build(e, Rate, new EngineTable.Settings(0.3f, 2, 0.2f), EngineTable.GameLevels(e), EngineTable.LoadsByMap(e));

    [Fact]
    public void ATableReadBackIsTheOneWritten()
    {
        var e = MachineRegistry.VehicleFor("i4_midsize").Engine;
        var t = Coarse(e);
        var file = new MemoryStream();
        t.Write(file, "k1");

        file.Position = 0;
        var back = EngineTable.Read(file, "k1");
        Assert.NotNull(back);
        Assert.Equal(t.Rpms, back.Rpms);
        Assert.Equal(t.Loads, back.Loads);
        Assert.Equal(t.Cycles, back.Cycles);
        Assert.Equal(t.ByMap, back.ByMap);
        Assert.Equal(t.Bytes, back.Bytes);
        for (int l = 0; l < t.Loads; l++)
            for (int r = 0; r < t.Rpms.Length; r++)
            {
                EngineTable.Point a = t.Points[l, r], b = back.Points[l, r];
                Assert.Equal(a.Ex, b.Ex); Assert.Equal(a.In, b.In); Assert.Equal(a.Bl, b.Bl);
                Assert.Equal((a.ExScale, a.InScale, a.BlScale), (b.ExScale, b.InScale, b.BlScale));
                Assert.Equal(a.Starts, b.Starts);
                Assert.Equal((a.Map, a.Torque, a.Throttle, a.Open), (b.Map, b.Torque, b.Throttle, b.Open));
            }
        // The pedal's law is worked out from the points again, so it reads the same.
        for (int r = 0; r < t.Rpms.Length - 1; r++)
            foreach (float pedal in new[] { 0f, 0.1f, 0.3f, 0.6f, 1f })
                Assert.Equal(t.LoadFromThrottle(r, 0.5f, pedal), back.LoadFromThrottle(r, 0.5f, pedal));

        // Under another key it is not read, and a cut-off file is not a table.
        file.Position = 0;
        Assert.Null(EngineTable.Read(file, "k2"));
        var cut = new MemoryStream(file.ToArray()[..(int)(file.Length / 2)]);
        Assert.ThrowsAny<IOException>(() => EngineTable.Read(cut, "k1"));
    }

    /// <summary>The key is the model's whole profile and the recording: the same model keys the same in any build of
    /// the object, and a retuned one, another rate or the valve jet off keys otherwise. Every preset can be keyed.</summary>
    [Fact]
    public void AKeyNamesTheModelAndTheRecording()
    {
        var e = MachineRegistry.VehicleFor("i4_midsize").Engine;
        string k = EngineTables.Key(e, Rate, true);
        Assert.Equal(k, EngineTables.Key(MachineRegistry.VehicleFor("i4_midsize").Engine with { }, Rate, true));
        Assert.NotEqual(k, EngineTables.Key(e with { BoreMm = e.BoreMm + 0.5f }, Rate, true));
        Assert.NotEqual(k, EngineTables.Key(e with { Mechanical = e.Mechanical with { TurboLagSeconds = e.Mechanical.TurboLagSeconds + 0.1f } }, Rate, true));
        Assert.NotEqual(k, EngineTables.Key(e, 44100, true));
        Assert.NotEqual(k, EngineTables.Key(e, Rate, false));
        foreach (var p in EngineProfile.Presets.Values) Assert.Equal(20, EngineTables.Key(p(), Rate, true).Length);
    }

    /// <summary>A model whose table is kept in the folder is ready in a moment, read, not recorded (a recording takes
    /// half a minute of a core).</summary>
    [Fact]
    public void AKeptTableIsReadNotRecorded()
    {
        var dir = Directory.CreateTempSubdirectory("openfps-tables-");
        try
        {
            // A model of its own, so no other test's entry answers for it (equal models share one).
            var i4 = MachineRegistry.VehicleFor("i4_midsize").Engine;
            var e = i4 with { BoreMm = i4.BoreMm + 0.03f };
            using (var f = File.Create(EngineTables.FileOf(dir.FullName, e, EngineTables.Key(e, Rate, true))))
                Coarse(e).Write(f, EngineTables.Key(e, Rate, true));
            EngineTables.Folder = dir.FullName;
            Assert.Null(EngineTables.For(e, Rate, true));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EngineTable? t = null;
            while (t == null && clock.Elapsed.TotalSeconds < 10) { Thread.Sleep(20); t = EngineTables.For(e, Rate, true); }
            Assert.NotNull(t);
            Assert.Contains("read in", EngineTables.Status());
        }
        finally
        {
            EngineTables.Folder = null;
            dir.Delete(recursive: true);
        }
    }

    [Fact]
    public void EqualModelsShareOneTable()
    {
        // Each mower makes its engine's profile anew: six mowers were six recordings and six tables held.
        var i4 = MachineRegistry.VehicleFor("i4_midsize").Engine;
        var first = i4 with { BoreMm = i4.BoreMm + 0.05f };
        var again = first with { };
        Assert.NotSame(first, again);
        var table = Coarse(first);
        EngineTables.Install(first, Rate, true, table);
        Assert.Null(EngineTables.For(again, Rate, true));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        EngineTable? t = null;
        while (t == null && clock.Elapsed.TotalSeconds < 10) { Thread.Sleep(20); t = EngineTables.For(again, Rate, true); }
        Assert.Same(table, t);
    }
}
