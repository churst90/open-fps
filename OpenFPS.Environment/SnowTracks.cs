using System.Collections.Concurrent;
using System.Numerics;

namespace OpenFPS.Environment;

/// <summary>
/// What wheels and feet have pressed into the snow lying (docs/SNOW_AND_TRACTION.md 2, step 3), per metre cell:
/// the share of each bed's snow pressed to packed snow, the share of that wetted by a thaw, and the share a refreeze
/// has made ice. The black ice of a lane is its packed snow, wetted and frozen again.
///
/// The server keeps one a map for its tyres; each client keeps its own from the vehicles and walkers it sees, which
/// are the server's (Cody's decision 2, 2026-12-10), so nothing new crosses the wire. Readers on other threads (the
/// sound's placement, a car's step) read without a lock; pressing and stepping take one.
/// </summary>
public sealed class SnowTracks
{
    /// <summary>A cell's side, m: about a tyre's track across, so a lane's two wheel tracks are cells of their own
    /// and the crown between them is left loose.</summary>
    public const float CellMetres = 1f;

    /// <summary>
    /// The passes over a cell that press its loose snow by e, each pressing the loose share left by its
    /// 1/<see cref="PassesToPack"/>: a lane is 95 % packed after 300 passes, the plan's "a few hundred". A foot
    /// presses as a tyre does, a stand-in until step 4 gives each its own pressure and sinkage (Bekker).
    /// </summary>
    public const float PassesToPack = 100f;

    /// <summary>The fastest a presser moves between two of its samples and still rolls over the cells between, m/s,
    /// a cell's side allowed besides: faster is a jump (a teleport, a respawn, a car put back on the road), which
    /// presses nothing. Samples are as far apart as a client is sent a far car's state, a fifth of a second.</summary>
    public const float FastestMetresPerSecond = 120f;

    /// <summary>How often the cells take the weather, s: thaws and refreezes take hours.</summary>
    public const float StepSeconds = 1f;

    /// <summary>A presser not seen for this long is forgotten, s, so the next sample of it starts afresh.</summary>
    public const float ForgetSeconds = 30f;

    private struct Pressed
    {
        public float Packed, Wet, Iced;
    }

    private struct Cell
    {
        public Pressed Open, Road;
    }

    private struct Presser
    {
        public float X, Z;
        public double Time;
    }

    // The beds' columns the cells were last stepped in, read whole by the readers.
    private sealed record Beds(SnowColumn Open, SnowColumn Road);

    private readonly ConcurrentDictionary<long, Cell> _cells = new();
    private readonly Dictionary<long, Presser> _pressers = new();
    private readonly object _lock = new();
    private Beds _beds = new(default, default);
    private double _latest = double.NegativeInfinity;
    private float _owed;
    private volatile bool _lying;

    /// <summary>Whether any bed holds snow: with none, nothing is pressed or kept.</summary>
    public bool Lying => _lying;

    /// <summary>The cells kept, for the tests and the cost.</summary>
    public int CellCount => _cells.Count;

    /// <summary>
    /// A thing at <paramref name="position"/>, turned by <paramref name="rotation"/>, pressing the snow at each point of
    /// <paramref name="footprint"/> (in its own frame, x right and z forward) at <paramref name="time"/>, s: each point
    /// rolls over the cells between where it was last seen and where it is now. <paramref name="id"/> names the thing.
    /// </summary>
    public void Press(int id, double time, Vector3 position, Quaternion rotation, ReadOnlySpan<Vector2> footprint)
    {
        if (!_lying) return;
        lock (_lock)
        {
            if (time > _latest) _latest = time;
            for (int i = 0; i < footprint.Length; i++)
            {
                var at = footprint[i] == Vector2.Zero ? position
                    : position + Vector3.Transform(new Vector3(footprint[i].X, 0f, footprint[i].Y), rotation);
                PressPoint(KeyOf(id, i), time, at.X, at.Z);
            }
        }
    }

    private void PressPoint(long key, double time, float x, float z)
    {
        if (!float.IsFinite(x) || !float.IsFinite(z)) return;
        if (_pressers.TryGetValue(key, out var was))
        {
            // The same sample again (a state repeated, a client folding it twice) presses nothing more.
            if (time <= was.Time && x == was.X && z == was.Z) return;
            float dx = x - was.X, dz = z - was.Z;
            float d = MathF.Sqrt(dx * dx + dz * dz);
            if (time > was.Time && d <= FastestMetresPerSecond * (float)(time - was.Time) + CellMetres)
                Roll(was.X, was.Z, dx, dz, d);
        }
        _pressers[key] = new Presser { X = x, Z = z, Time = time };
    }

    // Rolls a run of d metres over the cells under it, in pieces of half a cell, each piece pressing the cell at
    // its middle by its length over a cell's: a cell crossed straight is one pass.
    private void Roll(float x0, float z0, float dx, float dz, float d)
    {
        if (!(d > 1e-3f)) return;
        int pieces = (int)MathF.Ceiling(d / (0.5f * CellMetres));
        float passes = d / pieces / CellMetres;
        for (int k = 0; k < pieces; k++)
        {
            float t = (k + 0.5f) / pieces;
            long cell = CellOf(x0 + dx * t, z0 + dz * t);
            _cells.TryGetValue(cell, out var c);
            PressBed(ref c.Open, passes);
            PressBed(ref c.Road, passes);
            _cells[cell] = c;
        }
    }

    private static void PressBed(ref Pressed s, float passes)
        => s.Packed += (1f - s.Packed) * MathF.Min(1f, passes / PassesToPack);

    /// <summary>
    /// The cells in the weather for <paramref name="dt"/> seconds: the beds' columns as they are now and the air at
    /// <paramref name="celsius"/>. New snow buries what was pressed; a thaw wets the packed snow not yet ice; a frost
    /// freezes the wetted packed snow to ice in the share the bed's held water freezes (SnowPack's refreeze): the
    /// water binds the grains it holds. A bed melted or cleared bare takes its cells' presses with it.
    /// </summary>
    public void Step(SnowColumn open, SnowColumn road, float celsius, float dt)
    {
        if (!(dt >= 0f)) return;
        lock (_lock)
        {
            _owed += dt;
            bool lying = open.SnowMm > 0f || road.SnowMm > 0f;
            if (!lying)
            {
                if (!_cells.IsEmpty) _cells.Clear();
                _pressers.Clear();
                _owed = 0f;
                _beds = new Beds(open, road);
                _lying = false;
                return;
            }
            // Snow come to lie on bare beds: what is pressed from now is pressed into it.
            if (!_lying) _beds = new Beds(open, road);
            _lying = true;
            // The beds the cells were stepped in stay until the next step, so the snow fallen between is new.
            if (_owed < StepSeconds) return;
            _owed = 0f;
            var was = _beds;
            var openStep = BedStep.Of(was.Open, open, celsius);
            var roadStep = BedStep.Of(was.Road, road, celsius);
            foreach (var (key, c) in _cells)
            {
                var next = c;
                openStep.Apply(ref next.Open);
                roadStep.Apply(ref next.Road);
                if (next.Open.Packed <= 0f && next.Road.Packed <= 0f) _cells.TryRemove(key, out _);
                else _cells[key] = next;
            }
            _beds = new Beds(open, road);
            if (_pressers.Count > 0)
            {
                List<long>? stale = null;
                foreach (var (key, p) in _pressers)
                    if (_latest - p.Time > ForgetSeconds) (stale ??= new()).Add(key);
                if (stale != null) foreach (var key in stale) _pressers.Remove(key);
            }
        }
    }

    // One bed's weather since the last step, the same for every cell on it.
    private readonly record struct BedStep(bool Bare, float Buried, bool Wet, float Freezes)
    {
        public static BedStep Of(SnowColumn was, SnowColumn now, float celsius)
        {
            if (!(now.SnowMm > 0f)) return new BedStep(true, 1f, false, 0f);
            // Only new snow adds to the snow: what fell since is loose, over what was pressed.
            float buried = now.SnowMm > was.SnowMm && was.SnowMm > 0f ? was.SnowMm / now.SnowMm
                : was.SnowMm > 0f ? 1f : 0f;
            bool cold = celsius < 0f;
            bool wet = !cold && now.LiquidMm > 0f;
            // The share of the held water frozen since: all of it once none is left.
            float freezes = !cold ? 0f : was.LiquidMm > 0f ? Math.Clamp(1f - now.LiquidMm / was.LiquidMm, 0f, 1f) : 1f;
            return new BedStep(false, buried, wet, freezes);
        }

        public void Apply(ref Pressed s)
        {
            if (Bare) { s = default; return; }
            s.Packed *= Buried; s.Wet *= Buried; s.Iced *= Buried;
            if (Wet) s.Wet = MathF.Max(0f, s.Packed - s.Iced);
            else if (Freezes > 0f)
            {
                float frozen = s.Wet * Freezes;
                s.Iced = MathF.Min(s.Packed, s.Iced + frozen);
                s.Wet -= frozen;
            }
        }
    }

    /// <summary>
    /// The top on <paramref name="bed"/> at (<paramref name="x"/>, <paramref name="z"/>) where the bed's own top is
    /// <paramref name="bedTop"/>: Ice where the ice outweighs the snow, as a bed's top is read (SnowGround.Top), the
    /// cell's refrozen snow counted as ice; else the bed's own.
    /// </summary>
    public string TopAt(SnowBed bed, float x, float z, string bedTop)
        => _cells.TryGetValue(CellOf(x, z), out var c) ? Top(bed, c, bedTop) : bedTop;

    /// <summary>The top under the point <paramref name="part"/> of the thing <paramref name="id"/> as it last pressed,
    /// or the bed's own where it has not: traffic reads its own wheels' cells this way.</summary>
    public string TopUnder(int id, int part, SnowBed bed, string bedTop)
    {
        Presser p;
        lock (_lock)
            if (!_pressers.TryGetValue(KeyOf(id, part), out p)) return bedTop;
        return TopAt(bed, p.X, p.Z, bedTop);
    }

    /// <summary>
    /// The loose snow on <paramref name="bed"/> at (<paramref name="x"/>, <paramref name="z"/>), metres deep and kg/m³:
    /// the bed's snow less the share pressed there, what a tyre still sinks into (SnowSinkage). None where ice is the top.
    /// </summary>
    public (float Metres, float Density) LooseAt(SnowBed bed, float x, float z)
        => Loose(bed, _cells.TryGetValue(CellOf(x, z), out var c) ? c : default);

    /// <summary>The loose snow under the point <paramref name="part"/> of the thing <paramref name="id"/> as it last
    /// pressed, or the bed's own, untouched, where it has not (<see cref="LooseAt"/>).</summary>
    public (float Metres, float Density) LooseUnder(int id, int part, SnowBed bed)
    {
        Presser p;
        lock (_lock)
            if (!_pressers.TryGetValue(KeyOf(id, part), out p)) return Loose(bed, default);
        return LooseAt(bed, p.X, p.Z);
    }

    private (float Metres, float Density) Loose(SnowBed bed, in Cell c)
    {
        var s = bed == SnowBed.Road ? c.Road : c.Open;
        var beds = Volatile.Read(ref _beds);
        var column = bed == SnowBed.Road ? beds.Road : beds.Open;
        if (!(column.SnowMm > 0f) || !(column.Density > 0f)) return (0f, 0f);
        float ice = column.IceMm + s.Iced * column.SnowMm, snow = (1f - s.Iced) * column.SnowMm;
        if (ice > snow) return (0f, 0f);
        return ((1f - Math.Clamp(s.Packed, 0f, 1f)) * column.SnowMm / column.Density, column.Density);
    }

    private string Top(SnowBed bed, in Cell c, string bedTop)
    {
        var s = bed == SnowBed.Road ? c.Road : c.Open;
        if (!(s.Iced > 0f)) return bedTop;
        var beds = Volatile.Read(ref _beds);
        var column = bed == SnowBed.Road ? beds.Road : beds.Open;
        float ice = column.IceMm + s.Iced * column.SnowMm, snow = (1f - s.Iced) * column.SnowMm;
        return ice > snow ? "Ice" : bedTop;
    }

    /// <summary>The share of <paramref name="bed"/>'s snow pressed at a point, and the share of it refrozen to ice.</summary>
    public (float Packed, float Iced) At(SnowBed bed, float x, float z)
    {
        if (!_cells.TryGetValue(CellOf(x, z), out var c)) return (0f, 0f);
        var s = bed == SnowBed.Road ? c.Road : c.Open;
        return (s.Packed, s.Iced);
    }

    private static long KeyOf(int id, int part) => ((long)id << 8) | (byte)part;

    private static long CellOf(float x, float z)
    {
        long i = (long)MathF.Floor(x / CellMetres), j = (long)MathF.Floor(z / CellMetres);
        return (i << 32) ^ (j & 0xFFFFFFFFL);
    }
}
