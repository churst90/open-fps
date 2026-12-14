using System.Collections.Concurrent;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using OpenFPS.Acoustics;
using OpenFPS.Audio.Core;
using OpenFPS.Native.SteamAudio;

namespace OpenFPS.Audio.SteamAudio;

/// <summary>
/// A baked tail cell: Steam Audio's own reflections bake for the probes in one 64 m square, keyed by the
/// geometry and materials within 100 m (stage 0's reach). The file is a small header and the probe batch as
/// Steam Audio serializes it, Brotli'd.
/// </summary>
internal static class TailBakeFormat
{
    public const int Magic = 0x314B4254;                 // "TBK1"
    public const int Version = 1;

    public static byte[] Write(long key, int cx, int cz, int rate, int order, float duration, int probes, byte[] serialized)
    {
        var packed = Pack(serialized);
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write(Magic); w.Write(Version);
            w.Write(key); w.Write(cx); w.Write(cz); w.Write(rate);
            w.Write(order); w.Write(duration); w.Write(probes);
            w.Write(serialized.Length); w.Write(packed.Length);
            w.Write(packed);
        }
        return ms.ToArray();
    }

    public static (long Key, int Cx, int Cz, int Rate, int Order, float Duration, int Probes, byte[] Serialized)? Read(byte[] bytes, int rate)
    {
        try
        {
            using var ms = new MemoryStream(bytes);
            using var r = new BinaryReader(ms);
            if (r.ReadInt32() != Magic || r.ReadInt32() != Version) return null;
            long key = r.ReadInt64();
            int cx = r.ReadInt32(), cz = r.ReadInt32(), cellRate = r.ReadInt32();
            int order = r.ReadInt32(); float duration = r.ReadSingle(); int probes = r.ReadInt32();
            int raw = r.ReadInt32(), packed = r.ReadInt32();
            if (cellRate != rate || raw < 0 || packed < 0 || r.BaseStream.Length - r.BaseStream.Position < packed) return null;
            var compressed = r.ReadBytes(packed);
            var serialized = Unpack(compressed, raw);
            if (serialized == null) return null;
            return (key, cx, cz, cellRate, order, duration, probes, serialized);
        }
        catch (Exception) { return null; }
    }

    public static string FileName(int cx, int cz) => $"cell_{cx}_{cz}.tbk";

    public static (int Cx, int Cz) CellOf(Vector3 at)
        => ((int)MathF.Floor(at.X / TailBakeKey.CellMetres), (int)MathF.Floor(at.Z / TailBakeKey.CellMetres));

    private static byte[] Pack(byte[] raw)
    {
        var packed = new byte[BrotliEncoder.GetMaxCompressedLength(raw.Length)];
        if (!BrotliEncoder.TryCompress(raw, packed, out int written, 4, 22)) throw new InvalidOperationException("tail bake: Brotli refused a cell");
        return packed[..written];
    }

    private static byte[]? Unpack(byte[] packed, int raw)
    {
        var bytes = new byte[raw];
        if (!BrotliDecoder.TryDecompress(packed, bytes, out int written) || written != raw) return null;
        return bytes;
    }
}

/// <summary>
/// The geometry a cell's bake is good for: everything within 100 m of it, quantised so the same map hashes
/// the same on every machine. A change further out cannot change the cell's answer (stage 0: the decay time
/// settles within 100 m), so it must not make the cell stale.
/// </summary>
internal static class TailBakeKey
{
    public const float CellMetres = 64f;
    public const float ReachMetres = 100f;
    private const float Quantum = 100f;                 // a centimetre
    private const float RotationQuantum = 10000f;

    public static long Of(int cx, int cz, IReadOnlyList<EarlyReflections.Solid> solids)
    {
        var near = new List<long>(solids.Count);
        float minX = cx * CellMetres - ReachMetres, maxX = (cx + 1) * CellMetres + ReachMetres;
        float minZ = cz * CellMetres - ReachMetres, maxZ = (cz + 1) * CellMetres + ReachMetres;
        foreach (var b in solids)
        {
            var (lo, hi) = Extents(b.Center, b.Size, b.Rotation);
            if (hi.X < minX || lo.X > maxX || hi.Z < minZ || lo.Z > maxZ) continue;
            near.Add(Hash(b.Center, b.Size, b.Rotation, b.Material));
        }
        near.Sort();
        ulong h = 1469598103934665603UL;
        void Mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
        Mix(cx); Mix(cz); Mix(near.Count);
        foreach (long v in near) Mix(v);
        return (long)h;
    }

    public static long Of(int cx, int cz, IReadOnlyList<AcousticBox> boxes)
    {
        var solids = new List<EarlyReflections.Solid>(boxes.Count);
        foreach (var b in boxes) solids.Add(new EarlyReflections.Solid(b.Center, b.Size, b.Rotation, b.Material));
        return Of(cx, cz, solids);
    }

    private static long Hash(Vector3 centre, Vector3 size, Quaternion rotation, string material)
    {
        ulong h = 1469598103934665603UL;
        void Mix(long v) { h ^= (ulong)v; h *= 1099511628211UL; }
        int Q(float v) => (int)MathF.Round(v * Quantum);
        int R(float v) => (int)MathF.Round(v * RotationQuantum);
        Mix(Q(centre.X)); Mix(Q(centre.Y)); Mix(Q(centre.Z));
        Mix(Q(size.X)); Mix(Q(size.Y)); Mix(Q(size.Z));
        Mix(R(rotation.X)); Mix(R(rotation.Y)); Mix(R(rotation.Z)); Mix(R(rotation.W));
        foreach (char c in material) Mix(c);
        return (long)h;
    }

    public static (Vector3 Lo, Vector3 Hi) Extents(Vector3 centre, Vector3 size, Quaternion rotation)
    {
        var half = size * 0.5f;
        var lo = new Vector3(float.MaxValue); var hi = new Vector3(float.MinValue);
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -half.X : half.X, (i & 2) == 0 ? -half.Y : half.Y, (i & 4) == 0 ? -half.Z : half.Z);
            var w = centre + Vector3.Transform(corner, rotation);
            lo = Vector3.Min(lo, w); hi = Vector3.Max(hi, w);
        }
        return (lo, hi);
    }
}

/// <summary>
/// Reads a folder of cell files and keeps their Steam Audio probe batches. A cell and its eight neighbours
/// load as Build jobs; the tracer adds and removes their batches on the simulator. A missing, stale or
/// other-rate cell leaves the trace live.
/// </summary>
internal sealed class TailBakeReader : IDisposable
{
    private sealed class Slot
    {
        public IntPtr Batch;
        public IntPtr SerializedObject;
        public GCHandle Pin;
        public int KeyVersion = -1;
        public bool Stale;
        public long MissingUntil;
        public int Probes;
    }

    private readonly IntPtr _context;
    private readonly string _folder;
    private readonly int _rate;
    private readonly Func<bool> _on;
    private readonly Func<Action, bool> _start;
    private readonly Func<byte[], IntPtr>? _load;
    private readonly ConcurrentDictionary<(int, int), Slot> _cells = new();
    private readonly ConcurrentDictionary<(int, int), byte> _loading = new();
    private volatile EarlyReflections.Solid[] _solids = Array.Empty<EarlyReflections.Solid>();
    private int _version;
    private int _misses;
    private int _disposed;
    private long _loads, _asked, _answered;

    public TailBakeReader(IntPtr context, string folder, int rate, Func<bool> on, Func<Action, bool>? start = null,
                          Func<byte[], IntPtr>? load = null)
    {
        _context = context; _folder = folder; _rate = rate; _on = on; _load = load;
        _start = start ?? ((Func<Action, bool>)(work => { BackgroundWork.Build(work); return true; }));
    }

    public bool On => _on();
    public string Folder => _folder;
    public long Loads => Interlocked.Read(ref _loads);
    public long Asked => Interlocked.Read(ref _asked);
    public long Answered => Interlocked.Read(ref _answered);

    /// <summary>The geometry moves the version only when it changes: the listener moving must not make every
    /// cell stale and send it back to disk. Called from SetScene, not from SetListener.</summary>
    public void SetGeometry(IReadOnlyList<EarlyReflections.Solid> solids)
    {
        var array = solids as EarlyReflections.Solid[] ?? solids.ToArray();
        if (_solids.AsSpan().SequenceEqual(array)) return;
        _solids = array;
        Interlocked.Increment(ref _version);
    }

    public void NoteListener(Vector3 at)
    {
        if (!On) return;
        var (cx, cz) = CellOf(at);
        int version = Volatile.Read(ref _version);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++) Ensure(cx + dx, cz + dz, version);
    }

    /// <summary>
    /// The probe batches that answer at this ear now, when its cell and key hold; false: trace live. Called
    /// on the tracer thread, which adds and removes the batches on its simulator.
    /// </summary>
    public bool TryUse(Vector3 at, out IntPtr[] batches)
    {
        batches = Array.Empty<IntPtr>();
        if (!On) return false;
        var (cx, cz) = CellOf(at);
        int version = Volatile.Read(ref _version);
        if (!_cells.TryGetValue((cx, cz), out var home)) return false;
        lock (home)
        {
            if (home.Batch == IntPtr.Zero || home.Stale || home.KeyVersion != version) return false;
        }
        var found = new List<IntPtr>(9);
        for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
            {
                if (!_cells.TryGetValue((cx + dx, cz + dz), out var slot)) continue;
                lock (slot)
                {
                    if (slot.Batch == IntPtr.Zero || slot.Stale || slot.KeyVersion != version) continue;
                    found.Add(slot.Batch);
                }
            }
        if (found.Count == 0) return false;
        batches = found.ToArray();
        return true;
    }

    private IntPtr _simulator;
    private readonly HashSet<IntPtr> _attached = new();

    /// <summary>Attaches the probe batches that answer at this ear to the simulator and drops the ones no longer
    /// near, committing before the caller runs the simulator; false: trace live. Tracer thread only.</summary>
    public bool Use(IntPtr simulator, Vector3 at)
    {
        Interlocked.Increment(ref _asked);
        if (_simulator != simulator) { DetachAll(); _simulator = simulator; }
        if (!TryUse(at, out var batches)) { DetachAll(); return false; }
        Interlocked.Increment(ref _answered);
        bool changed = false;
        foreach (var old in _attached.ToArray())
            if (Array.IndexOf(batches, old) < 0)
            {
                Phonon.iplSimulatorRemoveProbeBatch(_simulator, old);
                _attached.Remove(old);
                changed = true;
            }
        foreach (var b in batches)
            if (_attached.Add(b))
            {
                Phonon.iplSimulatorAddProbeBatch(_simulator, b);
                changed = true;
            }
        if (changed) Phonon.iplSimulatorCommit(_simulator);
        return true;
    }

    private void DetachAll()
    {
        if (_attached.Count == 0) return;
        foreach (var b in _attached) Phonon.iplSimulatorRemoveProbeBatch(_simulator, b);
        _attached.Clear();
        if (_simulator != IntPtr.Zero) Phonon.iplSimulatorCommit(_simulator);
    }

    public (bool On, int Loaded, int Stale, int Missing) Status()
    {
        int loaded = 0, stale = 0;
        foreach (var slot in _cells.Values)
            lock (slot)
            {
                if (slot.Batch != IntPtr.Zero) loaded++;
                if (slot.Stale) stale++;
            }
        return (On, loaded, stale, Volatile.Read(ref _misses));
    }

    private void Ensure(int cx, int cz, int version)
    {
        var key = (cx, cz);
        long now = OpenFPS.Sound.RealTime.Ticks;
        if (_cells.TryGetValue(key, out var slot))
        {
            if (Volatile.Read(ref slot.KeyVersion) == version) return;
            if (slot.MissingUntil > now) return;
        }
        if (!_loading.TryAdd(key, 0)) return;
        var solids = _solids;
        _start(() =>
        {
            try { Load(cx, cz, version, solids); }
            finally { _loading.TryRemove(key, out _); }
        });
    }

    private void Load(int cx, int cz, int version, IReadOnlyList<EarlyReflections.Solid> solids)
    {
        var header = ReadHeader(Path.Combine(_folder, TailBakeFormat.FileName(cx, cz)));
        var slot = _cells.GetOrAdd((cx, cz), _ => new Slot());
        long key = TailBakeKey.Of(cx, cz, solids);
        lock (slot)
        {
            if (header == null)
            {
                if (slot.Batch == IntPtr.Zero) { slot.MissingUntil = OpenFPS.Sound.RealTime.Ticks + 10 * TimeSpan.TicksPerSecond; Interlocked.Increment(ref _misses); }
                return;
            }
            var (fileKey, _, _, _, _, _, probes, serialized) = header.Value;
            if (fileKey != key) { slot.Stale = true; slot.KeyVersion = version; slot.Probes = probes; return; }
            if (_load != null)
            {
                var made = _load(serialized);
                if (made == IntPtr.Zero) return;
                ReleaseSlot(slot);
                slot.Batch = made;
                slot.SerializedObject = IntPtr.Zero;
                slot.Pin = default;
            }
            else
            {
                if (!LoadBatch(serialized, out var batch, out var obj, out var pin)) return;
                ReleaseSlot(slot);
                slot.Batch = batch;
                slot.SerializedObject = obj;
                slot.Pin = pin;
            }
            Interlocked.Increment(ref _loads);
            slot.Stale = false;
            slot.KeyVersion = version;
            slot.Probes = probes;
        }
    }

    private (long Key, int Cx, int Cz, int Rate, int Order, float Duration, int Probes, byte[] Serialized)? ReadHeader(string path)
    {
        try { return TailBakeFormat.Read(File.ReadAllBytes(path), _rate); }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private bool LoadBatch(byte[] serialized, out IntPtr batch, out IntPtr obj, out GCHandle pin)
    {
        batch = IntPtr.Zero; obj = IntPtr.Zero; pin = default;
        var handle = GCHandle.Alloc(serialized, GCHandleType.Pinned);
        try
        {
            var settings = new Phonon.IPLSerializedObjectSettings { data = handle.AddrOfPinnedObject(), size = (nuint)serialized.Length };
            if (Phonon.iplSerializedObjectCreate(_context, ref settings, out obj) != Phonon.IPL_STATUS_SUCCESS) { handle.Free(); return false; }
            if (Phonon.iplProbeBatchLoad(_context, obj, out batch) != Phonon.IPL_STATUS_SUCCESS)
            {
                Phonon.iplSerializedObjectRelease(ref obj);
                handle.Free();
                return false;
            }
            Phonon.iplProbeBatchCommit(batch);
            pin = handle;
            return true;
        }
        catch (Exception)
        {
            if (obj != IntPtr.Zero) Phonon.iplSerializedObjectRelease(ref obj);
            handle.Free();
            return false;
        }
    }

    private static void ReleaseSlot(Slot slot)
    {
        // Only a batch made by LoadBatch has a serialized object to release; a test's loader makes none.
        if (slot.SerializedObject != IntPtr.Zero)
        {
            if (slot.Batch != IntPtr.Zero) Phonon.iplProbeBatchRelease(ref slot.Batch);
            Phonon.iplSerializedObjectRelease(ref slot.SerializedObject);
            if (slot.Pin.IsAllocated) slot.Pin.Free();
        }
        slot.Batch = IntPtr.Zero;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        foreach (var slot in _cells.Values)
            lock (slot)
                ReleaseSlot(slot);
    }

    private static (int Cx, int Cz) CellOf(Vector3 at)
        => ((int)MathF.Floor(at.X / TailBakeKey.CellMetres), (int)MathF.Floor(at.Z / TailBakeKey.CellMetres));
}
