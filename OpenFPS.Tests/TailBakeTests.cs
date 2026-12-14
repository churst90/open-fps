using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Audio.SteamAudio;
using Xunit;

public class TailBakeTests
{
    private const int Rate = 44100;

    private static EarlyReflections.Solid Box(Vector3 at, Vector3 size, string material = "Concrete")
        => new(at, size, Quaternion.Identity, material);

    private static byte[] Payload(int n, byte seed)
    {
        var bytes = new byte[n];
        for (int i = 0; i < n; i++) bytes[i] = (byte)(seed + i * 17);
        return bytes;
    }

    [Fact]
    public void ACellReadsBackItsHeaderAndSteamAudioBytes()
    {
        var payload = Payload(4096, 7);
        var bytes = TailBakeFormat.Write(987654321L, -3, 5, Rate, 1, 2f, 64, payload);
        var back = TailBakeFormat.Read(bytes, Rate);
        Assert.NotNull(back);
        var cell = back!.Value;
        Assert.Equal(987654321L, cell.Key);
        Assert.Equal(-3, cell.Cx);
        Assert.Equal(5, cell.Cz);
        Assert.Equal(Rate, cell.Rate);
        Assert.Equal(1, cell.Order);
        Assert.Equal(2f, cell.Duration);
        Assert.Equal(64, cell.Probes);
        Assert.Equal(payload, cell.Serialized);
    }

    [Fact]
    public void ACellMadeTwiceWritesTheSameBytes()
    {
        var payload = Payload(3000, 3);
        Assert.Equal(TailBakeFormat.Write(1, 0, 0, Rate, 1, 2f, 10, payload),
                     TailBakeFormat.Write(1, 0, 0, Rate, 1, 2f, 10, payload));
        Assert.Null(TailBakeFormat.Read(TailBakeFormat.Write(1, 0, 0, 44100, 1, 2f, 10, payload), 48000));
    }

    [Fact]
    public void AKeyFollowsTheGeometryWithinItsReachAndNoFurther()
    {
        var near = Box(new Vector3(10f, 2f, 10f), new Vector3(4f, 4f, 4f));
        var solids = new List<EarlyReflections.Solid> { near };
        long key = TailBakeKey.Of(0, 0, solids);
        Assert.Equal(key, TailBakeKey.Of(0, 0, new List<EarlyReflections.Solid> { near }));
        var moved = near with { Center = near.Center + new Vector3(0.01f, 0f, 0f) };
        Assert.NotEqual(key, TailBakeKey.Of(0, 0, new List<EarlyReflections.Solid> { moved }));
        var material = near with { Material = "Wood" };
        Assert.NotEqual(key, TailBakeKey.Of(0, 0, new List<EarlyReflections.Solid> { material }));
        var bigger = near with { Size = near.Size + new Vector3(0.02f, 0f, 0f) };
        Assert.NotEqual(key, TailBakeKey.Of(0, 0, new List<EarlyReflections.Solid> { bigger }));
        var far = Box(new Vector3(400f, 2f, 400f), new Vector3(4f, 4f, 4f));
        Assert.Equal(key, TailBakeKey.Of(0, 0, new List<EarlyReflections.Solid> { near, far }));
    }

    private static (TailBakeReader Reader, string Folder) Reader(List<EarlyReflections.Solid> solids)
    {
        string folder = Path.Combine(Path.GetTempPath(), "openfps-tailbake-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var reader = new TailBakeReader(IntPtr.Zero, folder, Rate, () => true, work => { work(); return true; });
        reader.SetGeometry(solids);
        return (reader, folder);
    }

    [Fact]
    public void AStaleOrMissingCellAnswersLive()
    {
        var solids = new List<EarlyReflections.Solid> { Box(new Vector3(10f, 2f, 10f), new Vector3(4f, 4f, 4f)) };
        var ear = new Vector3(10f, 1.7f, 10f);
        var (stale, staleFolder) = Reader(solids);
        try
        {
            var file = TailBakeFormat.Write(TailBakeKey.Of(0, 0, solids) ^ 1, 0, 0, Rate, 1, 2f, 4, Payload(64, 1));
            File.WriteAllBytes(Path.Combine(staleFolder, TailBakeFormat.FileName(0, 0)), file);
            stale.NoteListener(ear);
            Assert.False(stale.TryUse(ear, out _));
            Assert.Equal(1, stale.Status().Stale);
            var (missing, missingFolder) = Reader(solids);
            try
            {
                missing.NoteListener(ear);
                Assert.False(missing.TryUse(ear, out _));
                Assert.True(missing.Status().Missing > 0);
            }
            finally { Directory.Delete(missingFolder, recursive: true); }
        }
        finally { stale.Dispose(); Directory.Delete(staleFolder, recursive: true); }
    }

    [Fact]
    public void ListenerMovesOnUnchangedGeometryLoadTheCellOnceAndKeepAnswering()
    {
        var solids = new List<EarlyReflections.Solid> { Box(new Vector3(10f, 2f, 10f), new Vector3(4f, 4f, 4f)) };
        var ear = new Vector3(10f, 1.7f, 10f);
        string folder = Path.Combine(Path.GetTempPath(), "openfps-tailbake-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var file = TailBakeFormat.Write(TailBakeKey.Of(0, 0, solids), 0, 0, Rate, 1, 2f, 4, Payload(64, 4));
        File.WriteAllBytes(Path.Combine(folder, TailBakeFormat.FileName(0, 0)), file);
        int loads = 0;
        var reader = new TailBakeReader(IntPtr.Zero, folder, Rate, () => true,
            start: work => { work(); return true; },
            load: _ => { Interlocked.Increment(ref loads); return (IntPtr)0x1234; });
        try
        {
            reader.SetGeometry(solids);
            for (int i = 0; i < 50; i++)
            {
                // SetListener used to hand the geometry in again every update; the same points must not
                // move the version and send the cell back to disk.
                reader.SetGeometry(solids);
                reader.NoteListener(ear);
                Assert.True(reader.TryUse(ear, out var batches));
                Assert.Single(batches);
            }
            Assert.Equal(1, loads);
            Assert.Equal(1, reader.Loads);
            var moved = new List<EarlyReflections.Solid> { solids[0] with { Center = solids[0].Center + new Vector3(0.01f, 0f, 0f) } };
            reader.SetGeometry(moved);
            reader.NoteListener(ear);
            Assert.False(reader.TryUse(ear, out _));
            Assert.Equal(1, reader.Status().Stale);
        }
        finally { reader.Dispose(); Directory.Delete(folder, recursive: true); }
    }

    [Fact]
    public void AKeyMismatchDoesNotLoadTheCell()
    {
        var solids = new List<EarlyReflections.Solid>();
        var (reader, folder) = Reader(solids);
        try
        {
            var file = TailBakeFormat.Write(12345L, 0, 0, Rate, 1, 2f, 4, Payload(64, 2));
            File.WriteAllBytes(Path.Combine(folder, TailBakeFormat.FileName(0, 0)), file);
            reader.NoteListener(new Vector3(10f, 1.7f, 10f));
            Assert.False(reader.TryUse(new Vector3(10f, 1.7f, 10f), out _));
            Assert.Equal(1, reader.Status().Stale);
        }
        finally { reader.Dispose(); Directory.Delete(folder, recursive: true); }
    }
}
