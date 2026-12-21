using System.Security.Cryptography;
using OpenFPS.Audio.Core;
using OpenFPS.Models;
using OpenFPS.Native.Platform;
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

    /// <summary>
    /// Each kind clears its other builds as the world starts, with nothing stored: Sean's last build's tables (194 MB)
    /// stayed because they were only cleared at the first table stored. Each clears its own kind and keeps this build's,
    /// and tables are cleared only from a folder named rendercache.
    /// </summary>
    [Fact]
    public void OtherBuildsAreClearedWithNothingStored()
    {
        var top = Directory.CreateTempSubdirectory("openfps-sweep-");
        string root = Path.Combine(top.FullName, "rendercache");
        string Make(string under, string name)
        {
            string d = Path.Combine(under, name);
            Directory.CreateDirectory(d);
            File.WriteAllText(Path.Combine(d, "x.pcm"), "x");
            return d;
        }
        try
        {
            string oldDoor = Make(root, "000000000000-v1"), oldCart = Make(root, "cart-000000000000-v0"),
                   oldEngine = Make(root, "engine-000000000000-v0");
            string[] current = { Make(root, DoorRenderCache.Name), Make(root, CartRenderCache.Name), Make(root, EngineTables.Name) };
            new DoorRenderCache(current[0], shippedFolder: null).ClearOldBuilds();
            Assert.False(Directory.Exists(oldDoor));
            Assert.True(Directory.Exists(oldCart) && Directory.Exists(oldEngine), "the doors' sweep cleared another kind");
            new CartRenderCache(current[1], shippedFolder: null).ClearOldBuilds();
            Assert.False(Directory.Exists(oldCart));
            Assert.True(Directory.Exists(oldEngine), "the carts' sweep cleared the tables");
            AudioEngineFacade.ClearOldTables(current[2]);
            Assert.False(Directory.Exists(oldEngine));
            Assert.All(current, d => Assert.True(File.Exists(Path.Combine(d, "x.pcm")), d + " was cleared"));

            // A folder of tables the lab or a test names is not in the render cache: its neighbours stay.
            string beside = Make(top.FullName, "engine-000000000000-v0");
            AudioEngineFacade.ClearOldTables(Path.Combine(top.FullName, "tables", EngineTables.Name));
            Assert.True(Directory.Exists(beside));
        }
        finally
        {
            top.Delete(recursive: true);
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
    private static string Hash(EngineTable t)
    {
        var m = new MemoryStream();
        t.Write(m, "k");
        return Convert.ToHexString(SHA256.HashData(m.ToArray()));
    }

    /// <summary>
    /// A table recorded in slices is the table recorded whole, to the bit, and both are the one the recording made before
    /// it was cut into slices: the hashes below are of the written file of three coarse tables made by that code
    /// (2026-12-13, before the tables moved onto the work pool). A petrol engine steered by manifold, a diesel with no
    /// turbo (loads by pedal) and a turbo diesel (loads by boost).
    /// </summary>
    [Theory]
    [InlineData("i4_midsize", "382B1E93A9808262149D2A21295440A60377D49E20C91C26FA1BDA1473567A3B")]
    [InlineData("school_bus_na", "385558E01189CD5E6410ABB74BD04E1476132ED3E887EBA730162E5932ABF354")]
    [InlineData("diesel_truck", "F60446EE00CC55919556A238900705D3E4FDB4C1791FB1D0C24C8761B2568AD6")]
    public void ATableRecordedInSlicesIsTheOneRecordedWhole(string vehicle, string golden)
    {
        var e = MachineRegistry.VehicleFor(vehicle).Engine;
        var settings = new EngineTable.Settings(0.3f, 2, 0.2f);
        var rec = new EngineTable.Recording(e, Rate, settings, EngineTable.GameLevels(e), EngineTable.LoadsByMap(e));
        int steps = 0;
        while (rec.Step()) steps++;
        Assert.True(steps > 50, $"a recording is many short steps, not one ({steps})");
        Assert.Equal(Hash(Coarse(e)), Hash(rec.Table!));
        Assert.Equal(golden, Hash(rec.Table!));
    }

    /// <summary>The lanes run on whatever pool the host hands them and finish the models asked for, kept ones read.</summary>
    [Fact]
    public void LanesOnAPoolReadKeptTablesAndEnd()
    {
        var pool = new WorkPool(2);
        var dir = Directory.CreateTempSubdirectory("openfps-tables-pool-");
        try
        {
            var i4 = MachineRegistry.VehicleFor("i4_midsize").Engine;
            var models = Enumerable.Range(0, 4).Select(n => i4 with { BoreMm = i4.BoreMm + 0.11f + 0.01f * n }).ToArray();
            foreach (var e in models)
                using (var f = File.Create(EngineTables.FileOf(dir.FullName, e, EngineTables.Key(e, Rate, true))))
                    Coarse(e).Write(f, EngineTables.Key(e, Rate, true));
            EngineTables.Folder = dir.FullName;
            EngineTables.RunSteps = step => pool.SubmitSteps(JobClass.Build, step, name: "engine tables");
            foreach (var e in models) Assert.Null(EngineTables.For(e, Rate, true));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (models.Any(e => EngineTables.For(e, Rate, true) == null) && clock.Elapsed.TotalSeconds < 20) Thread.Sleep(20);
            Assert.All(models, e => Assert.NotNull(EngineTables.For(e, Rate, true)));
            while (pool.Completed(JobClass.Build) < 1 && clock.Elapsed.TotalSeconds < 20) Thread.Sleep(20);
            Assert.True(pool.Completed(JobClass.Build) >= 1, "the lanes end when nothing waits");
        }
        finally
        {
            EngineTables.RunSteps = null;
            EngineTables.Folder = null;
            pool.Stop();
            dir.Delete(recursive: true);
        }
    }
}
