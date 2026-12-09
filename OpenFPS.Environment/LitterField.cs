using System.Numerics;
using OpenFPS.Materials;
using OpenFPS.Physics;

namespace OpenFPS.Environment;

/// <summary>What lies on the ground of a loose layer (docs/PHYSICS_BOUNDARY.md 5.3 and 18.20, decision 5).
/// Only leaf litter is seeded today; grit, snow and sand wait for their own sources.</summary>
public enum LitterKind : byte { None, LeafLitter, Grit, Snow, Sand }

/// <summary>
/// One tile's ground as the litter is seeded from: its cells of material names, row by row from the
/// south-west. Its arrays are the host's (a terrain tile's), read only.
/// </summary>
public readonly record struct GroundPatch(float X0, float Z0, int NX, int NZ, float CellMetres, byte[] Cells, string[] Materials)
{
    public float SizeX => NX * CellMetres;
    public float SizeZ => NZ * CellMetres;

    /// <summary>The material over a point, or null where the patch does not cover it.</summary>
    public string? MaterialAt(float x, float z)
    {
        if (!(CellMetres > 0f) || x < X0 || z < Z0) return null;
        int i = (int)((x - X0) / CellMetres), j = (int)((z - Z0) / CellMetres);
        if (i < 0 || j < 0 || i >= NX || j >= NZ) return null;
        int k = j * NX + i;
        if (Materials.Length == 0) return null;
        int m = k < Cells.Length ? Cells[k] : 0;
        return m < Materials.Length ? Materials[m] : null;
    }
}

/// <summary>
/// A body of leaves the litter falls from (a tree's crown, a hedge, a wood): its footprint on the ground, centre,
/// half sizes along its own axes and the way its X axis points, and its height, from which the leaves drift.
/// </summary>
public readonly record struct LeafSource(float X, float Z, float HalfX, float HalfZ, float AxisX, float AxisZ, float Height)
{
    /// <summary>How far past the footprint the litter reaches, m: <see cref="LitterField.DriftPerHeight"/> heights.</summary>
    public float Reach => LitterField.DriftPerHeight * MathF.Max(0f, Height);

    /// <summary>The share of the ground covered at a point: whole under the footprint, falling to nothing at the reach
    /// past it.</summary>
    public float CoverAt(float x, float z)
    {
        float dx = x - X, dz = z - Z;
        float len = MathF.Sqrt(AxisX * AxisX + AxisZ * AxisZ);
        float ax = len > 0f ? AxisX / len : 1f, az = len > 0f ? AxisZ / len : 0f;
        float u = MathF.Abs(dx * ax + dz * az) - HalfX, v = MathF.Abs(-dx * az + dz * ax) - HalfZ;
        float outside = MathF.Sqrt(MathF.Max(0f, u) * MathF.Max(0f, u) + MathF.Max(0f, v) * MathF.Max(0f, v));
        if (outside <= 0f) return 1f;
        float reach = Reach;
        return reach > 0f ? MathF.Max(0f, 1f - outside / reach) : 0f;
    }

    /// <summary>A leafy body's footprint and height as a source, from its place, turn and box: the server and each
    /// client call this on the same map data, so both lay the same litter.</summary>
    public static LeafSource Of(System.Numerics.Vector3 position, System.Numerics.Quaternion rotation, System.Numerics.Vector3 size)
    {
        var axis = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitX, rotation);
        return new LeafSource(position.X, position.Z, 0.5f * size.X, 0.5f * size.Z, axis.X, axis.Z, size.Y);
    }

    /// <summary>The farthest the litter lies from the centre along either world axis, m.</summary>
    public float Extent => MathF.Sqrt(HalfX * HalfX + HalfZ * HalfZ) + Reach;
}

/// <summary>
/// The leaf-litter layer (docs/PHYSICS_BOUNDARY.md 5.3 and 18.20, decision 5): dry broadleaf litter from
/// tree cover and from the crowns, hedges and woods standing on the map, data per ground cell, not objects.
/// A cell holds its kind, cover, depth, moisture and how much is aloft; dry litter lifts when the air at 0.1 m is over its threshold (0.7 to 2.0 m/s by
/// fragment weight; Yan et al. 2016), is carried by the local air and set down when the air falls back;
/// wet litter is held until it dries. It is seeded from the land cover and the leafy bodies by the server and
/// by each client from the same map data, and the step reads one air sample per 64 m of ground, so a city's cover
/// costs a second's worth of arithmetic rather than a second's worth of gust field.
/// </summary>
public sealed class LitterField
{
    /// <summary>A cell's side, m: the land cover it is seeded from is 10 m, so 8 m loses no patch
    /// the cover knows.</summary>
    public const float DefaultCellMetres = 8f;

    /// <summary>The lowest and highest air speed that moves dry litter at 0.1 m, m/s (Yan et al. 2016,
    /// six litter types: 0.7 to 2.0). A cell's threshold lies between them by its fragments' weight.</summary>
    public const float DryThresholdMin = 0.7f;
    public const float DryThresholdMax = 2f;

    /// <summary>How far leaves drift past the body they fall from, in heights of that body. A willow's upper crown in
    /// Hokkaido dropped its leaves 15 to 25 m from the trunk and its lower crown 5 to 15 m, further with the wind of the
    /// leaf-fall season; one and a half heights of the leafy body puts a park crown 8 m deep 12 m past its drip line,
    /// inside that band. Cover falls off linearly out to it, a simple stand-in for the measured exponential decay.</summary>
    public const float DriftPerHeight = 1.5f;

    /// <summary>Under this share a cell holds no litter: a scattering of leaves is not a layer.</summary>
    public const float LeastCover = 0.05f;

    /// <summary>The height above the ground the litter's threshold is read at, m (Yan et al.).</summary>
    public const float LiftHeightMetres = 0.1f;

    /// <summary>Broadleaf litter's depth on a fully covered cell, m.</summary>
    public const float FullDepthMetres = 0.04f;

    /// <summary>Above this moisture share litter is wet and held, 0 to 1.</summary>
    public const float WetShare = 0.2f;

    /// <summary>The share of a cell's cover that can lift in a second at full excess, and the share of
    /// what is aloft that settles in a second when the air falls.</summary>
    public const float LiftSharePerSecond = 0.6f, SettleSharePerSecond = 0.8f;

    /// <summary>How long litter takes to dry in dry air and to wet in rain, s: an hour of drying as the
    /// surface loses its film, a minute of rain.</summary>
    public const float DrySeconds = 1800f, WetSeconds = 60f;

    /// <summary>The side of the coarse air cells the step reads: the slow eddies are 180 m and the
    /// threshold is a gust, so 64 m loses nothing the ear can place.</summary>
    public const float AirCellMetres = 64f;

    public float CellMetres { get; }
    public float X0 { get; }
    public float Z0 { get; }
    public int NX { get; }
    public int NZ { get; }

    private readonly LitterKind[] _kind;
    private readonly float[] _cover, _depth, _moisture, _threshold, _aloft;
    private readonly float[] _carried;
    private readonly List<int> _litter = new();
    /// <summary>Each litter cell's column, row and coarse air cell, kept beside it so a step does no
    /// division per cell.</summary>
    private readonly List<int> _litterI = new(), _litterJ = new(), _airOf = new();
    private readonly List<int> _touched = new();
    private float[] _speeds, _windX, _windZ;
    private int _airNX, _airNZ;

    /// <summary>The cells that hold litter (or litter aloft), so a step walks the cover and not the map.</summary>
    public int LitterCells => _litter.Count;

    /// <summary>How much cover lifted this step and how much settled, summed over the cells: the rate the
    /// rustle is heard at.</summary>
    public float LiftedLastStep { get; private set; }
    public float LandedLastStep { get; private set; }

    /// <summary>How much of the layer is in the air now, as the sum of the cells' aloft shares.</summary>
    public float AloftTotal { get; private set; }

    /// <summary>How many cells lifted or settled this step.</summary>
    public int CellsLiftedLastStep { get; private set; }
    public int CellsLandedLastStep { get; private set; }

    private LitterField(float x0, float z0, int nx, int nz, float cell)
    {
        X0 = x0; Z0 = z0; NX = nx; NZ = nz; CellMetres = cell;
        int n = nx * nz;
        _kind = new LitterKind[n];
        _cover = new float[n];
        _depth = new float[n];
        _moisture = new float[n];
        _threshold = new float[n];
        _aloft = new float[n];
        _carried = new float[n];
        _speeds = Array.Empty<float>();
        _windX = Array.Empty<float>();
        _windZ = Array.Empty<float>();
    }

    /// <summary>
    /// The layer over these tiles' ground: tree cover (Foliage) becomes dry broadleaf litter, a cell's
    /// threshold set between the measured ends by a stable hash of its place, never by a clock. Tiles
    /// are taken in the order given (the server sorts them by key), so two machines seed the same layer.
    /// </summary>
    public static LitterField Seed(IReadOnlyList<GroundPatch> patches, float moisture = 0f)
        => Seed(patches, Array.Empty<LeafSource>(), moisture);

    /// <summary>
    /// The layer from the land cover and from the bodies of leaves standing on the map: each crown, hedge or wood
    /// drops its litter under itself and drifting past it (<see cref="DriftPerHeight"/>). A cell takes the most any
    /// source gives it, so the order the sources come in does not matter.
    /// </summary>
    public static LitterField Seed(IReadOnlyList<GroundPatch> patches, IReadOnlyList<LeafSource> sources, float moisture = 0f)
    {
        if (patches.Count == 0 && sources.Count == 0)
            return new LitterField(0f, 0f, 0, 0, DefaultCellMetres);
        float minX = float.MaxValue, minZ = float.MaxValue, maxX = float.MinValue, maxZ = float.MinValue;
        foreach (var p in patches)
        {
            minX = MathF.Min(minX, p.X0); minZ = MathF.Min(minZ, p.Z0);
            maxX = MathF.Max(maxX, p.X0 + p.SizeX); maxZ = MathF.Max(maxZ, p.Z0 + p.SizeZ);
        }
        foreach (var src in sources)
        {
            float e = src.Extent;
            minX = MathF.Min(minX, src.X - e); minZ = MathF.Min(minZ, src.Z - e);
            maxX = MathF.Max(maxX, src.X + e); maxZ = MathF.Max(maxZ, src.Z + e);
        }
        float cell = DefaultCellMetres;
        int nx = Math.Max(1, (int)MathF.Ceiling((maxX - minX) / cell));
        int nz = Math.Max(1, (int)MathF.Ceiling((maxZ - minZ) / cell));
        var field = new LitterField(minX, minZ, nx, nz, cell);
        foreach (var patch in patches) field.SeedPatch(patch, moisture);
        foreach (var src in sources) field.SeedSource(src, moisture);
        return field;
    }

    private void SeedPatch(in GroundPatch patch, float moisture)
    {
        int i0 = Math.Max(0, (int)MathF.Floor((patch.X0 - X0) / CellMetres));
        int j0 = Math.Max(0, (int)MathF.Floor((patch.Z0 - Z0) / CellMetres));
        int i1 = Math.Min(NX - 1, (int)MathF.Floor((patch.X0 + patch.SizeX - X0) / CellMetres));
        int j1 = Math.Min(NZ - 1, (int)MathF.Floor((patch.Z0 + patch.SizeZ - Z0) / CellMetres));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float cx = X0 + (i + 0.5f) * CellMetres, cz = Z0 + (j + 0.5f) * CellMetres;
                string? material = patch.MaterialAt(cx, cz);
                if (!AcousticRegistry.IsLeaves(material)) continue;
                Lay(i, j, 1f, moisture);
            }
    }

    private void SeedSource(in LeafSource src, float moisture)
    {
        float e = src.Extent;
        int i0 = Math.Max(0, (int)MathF.Floor((src.X - e - X0) / CellMetres));
        int j0 = Math.Max(0, (int)MathF.Floor((src.Z - e - Z0) / CellMetres));
        int i1 = Math.Min(NX - 1, (int)MathF.Floor((src.X + e - X0) / CellMetres));
        int j1 = Math.Min(NZ - 1, (int)MathF.Floor((src.Z + e - Z0) / CellMetres));
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                float cover = src.CoverAt(X0 + (i + 0.5f) * CellMetres, Z0 + (j + 0.5f) * CellMetres);
                if (cover >= LeastCover) Lay(i, j, cover, moisture);
            }
    }

    /// <summary>Lays litter on a cell, keeping the most any source gave it.</summary>
    private void Lay(int i, int j, float cover, float moisture)
    {
        int k = j * NX + i;
        if (_kind[k] == LitterKind.None)
        {
            _litter.Add(k);
            _litterI.Add(i); _litterJ.Add(j); _airOf.Add(-1);
        }
        else if (_cover[k] >= cover) return;
        _kind[k] = LitterKind.LeafLitter;
        _cover[k] = cover;
        _depth[k] = FullDepthMetres * cover;
        _moisture[k] = Math.Clamp(moisture, 0f, 1f);
        // Fragment weight sets the threshold between the measured ends; a stable hash of the
        // cell's place stands for the mix a tree drops there.
        _threshold[k] = DryThresholdMin + (DryThresholdMax - DryThresholdMin) * Hash01(i, j);
        _aloft[k] = 0f;
    }

    /// <summary>Whether litter on this ground is heard underfoot or under a wheel: open ground (the table's ground
    /// family) that is not a road's carriageway. Leaves on a pavement, a road or a floor indoors are not built yet, so
    /// there the ground's own material stands.</summary>
    public static bool LiesOn(string? material)
        => !string.IsNullOrEmpty(material) && AcousticRegistry.GetProperties(material).Family == "ground"
           && !AcousticRegistry.IsCarriageway(material);

    /// <summary>The layer at a point: its kind, cover, depth, moisture and share aloft.</summary>
    public bool TryAt(float x, float z, out LitterKind kind, out float cover, out float depth, out float moisture, out float aloft)
    {
        kind = LitterKind.None; cover = depth = moisture = aloft = 0f;
        if (!(CellMetres > 0f) || x < X0 || z < Z0) return false;
        int i = (int)((x - X0) / CellMetres), j = (int)((z - Z0) / CellMetres);
        if (i < 0 || j < 0 || i >= NX || j >= NZ) return false;
        int k = j * NX + i;
        kind = _kind[k]; cover = _cover[k]; depth = _depth[k]; moisture = _moisture[k]; aloft = _aloft[k];
        return kind != LitterKind.None;
    }

    /// <summary>How much of the ground at a point is covered, 0 to 1.</summary>
    public float CoverAt(float x, float z)
        => TryAt(x, z, out _, out float cover, out _, out _, out _) ? cover : 0f;

    /// <summary>
    /// One step of the layer, once a second: wetting and drying, the lift at the threshold, the carry
    /// downwind and the set down. <paramref name="air"/> is the client's moving air when it has one
    /// (a bus can lift the litter too); null reads the weather's field alone. Deterministic: no clock
    /// but the moment passed in, no random.
    /// </summary>
    public void Step(WindWeather weather, AirWorld? air, double seconds, float dt = 1f, float rainMmPerHour = 0f)
    {
        LiftedLastStep = LandedLastStep = 0f;
        CellsLiftedLastStep = CellsLandedLastStep = 0;
        if (_litter.Count == 0) { AloftTotal = 0f; return; }
        if (!(dt > 0f)) return;
        bool raining = rainMmPerHour >= 0.05f;

        ReadAir(weather, air, seconds);
        float settle = MathF.Min(1f, SettleSharePerSecond * dt);
        float liftShare = MathF.Min(1f, LiftSharePerSecond * dt);
        // The wetting and drying factors are the step's, not the cell's: an exponential per cell was
        // most of a kilometre's step.
        float wetK = 1f - MathF.Exp(-dt / WetSeconds);
        float dryK = 1f - MathF.Exp(-dt / DrySeconds);
        bool anyAloft = false;

        for (int n = 0; n < _litter.Count; n++)
        {
            int k = _litter[n];
            // Wet in rain, dry in its absence; a film of water holds the litter until it is gone.
            float was = _moisture[k];
            if (raining || was > 0f)
                _moisture[k] = was + ((raining ? 1f : 0f) - was) * (raining ? wetK : dryK);

            if (_aloft[k] > 0f) anyAloft = true;
            int i = _litterI[n], j = _litterJ[n];
            float speed = AirSpeed(n, i, j);
            bool dry = _moisture[k] < WetShare;
            float threshold = _threshold[k];
            if (dry && speed > threshold && _cover[k] > 0f)
            {
                float excess = MathF.Min(1f, (speed - threshold) / MathF.Max(0.2f, threshold));
                float take = MathF.Min(_cover[k], liftShare * excess);
                if (take > 0f)
                {
                    _cover[k] -= take;
                    _depth[k] = MathF.Max(0f, _depth[k] * (1f - take / MathF.Max(1e-4f, _cover[k] + take)));
                    _aloft[k] += take;
                    anyAloft = true;
                    LiftedLastStep += take;
                    CellsLiftedLastStep++;
                }
            }
            else if (_aloft[k] > 0f && (!dry || speed < threshold * 0.85f))
            {
                float land = MathF.Min(_aloft[k], _aloft[k] * settle);
                _cover[k] = MathF.Min(1f, _cover[k] + land);
                _depth[k] = MathF.Min(FullDepthMetres, _depth[k] + land * FullDepthMetres);
                _aloft[k] -= land;
                LandedLastStep += land;
                CellsLandedLastStep++;
            }
        }

        // Carry what is aloft downwind; all of a cell's aloft goes to one cell (a whole step's travel),
        // and lands there if the air has fallen back or the litter is wet. A dry, calm step skips it.
        _touched.Clear();
        if (anyAloft)
        for (int n = 0; n < _litter.Count; n++)
        {
            int k = _litter[n];
            if (!(_aloft[k] > 0f)) continue;
            int i = _litterI[n], j = _litterJ[n];
            AirAt(n, out float vx, out float vz);
            int ti = i + (int)MathF.Round(vx * dt / CellMetres);
            int tj = j + (int)MathF.Round(vz * dt / CellMetres);
            ti = Math.Clamp(ti, 0, NX - 1);
            tj = Math.Clamp(tj, 0, NZ - 1);
            int tk = tj * NX + ti;
            if (tk == k) continue;
            float moved = _aloft[k];
            _aloft[k] = 0f;
            _carried[tk] += moved;
            if (!_touched.Contains(tk)) _touched.Add(tk);
        }
        foreach (int tk in _touched)
        {
            float carried = _carried[tk];
            _carried[tk] = 0f;
            if (carried == 0f) continue;
            int ti = tk % NX, tj = tk / NX;
            if (_kind[tk] == LitterKind.None)
            {
                _kind[tk] = LitterKind.LeafLitter;
                _threshold[tk] = DryThresholdMax;
                _airOf.Add(-1);
                _litter.Add(tk);
                _litterI.Add(ti); _litterJ.Add(tj);
            }
            float speed = AirSpeedAt(ti, tj);
            if (_moisture[tk] >= WetShare || speed < _threshold[tk] * 0.85f)
            {
                _cover[tk] = MathF.Min(1f, _cover[tk] + carried);
                _depth[tk] = MathF.Min(FullDepthMetres, _depth[tk] + carried * FullDepthMetres);
                LandedLastStep += carried;
            }
            else
                _aloft[tk] += carried;
        }

        if (!anyAloft) { AloftTotal = 0f; return; }
        float aloft = 0f;
        for (int n = 0; n < _litter.Count; n++) aloft += _aloft[_litter[n]];
        AloftTotal = aloft;
    }

    // ── The coarse air the step reads ───────────────────────────────────────────────────────────

    private void ReadAir(WindWeather weather, AirWorld? air, double seconds)
    {
        _airNX = Math.Max(1, (int)MathF.Ceiling(NX * CellMetres / AirCellMetres));
        _airNZ = Math.Max(1, (int)MathF.Ceiling(NZ * CellMetres / AirCellMetres));
        int n = _airNX * _airNZ;
        if (_speeds.Length != n)
        {
            _speeds = new float[n]; _windX = new float[n]; _windZ = new float[n];
        }
        for (int j = 0; j < _airNZ; j++)
            for (int i = 0; i < _airNX; i++)
            {
                float x = X0 + (i + 0.5f) * AirCellMetres;
                float z = Z0 + (j + 0.5f) * AirCellMetres;
                Vector3 v;
                if (air != null)
                    v = air.Sample(weather, new Vector3(x, LiftHeightMetres, z), LiftHeightMetres, seconds).Velocity;
                else
                {
                    var w = WindField.VelocityAt(weather, x, LiftHeightMetres, z, seconds);
                    v = new Vector3(w.X, 0f, w.Y);
                }
                int k = j * _airNX + i;
                _windX[k] = v.X; _windZ[k] = v.Z;
                _speeds[k] = MathF.Sqrt(v.X * v.X + v.Z * v.Z);
            }
    }

    private int AirIndexOf(int i, int j)
        => Math.Clamp((int)((j + 0.5f) * CellMetres / AirCellMetres), 0, _airNZ - 1) * _airNX
         + Math.Clamp((int)((i + 0.5f) * CellMetres / AirCellMetres), 0, _airNX - 1);

    private void AirAt(int n, out float vx, out float vz)
    {
        int k = _airOf[n];
        if (k < 0) k = _airOf[n] = AirIndexOf(_litterI[n], _litterJ[n]);
        vx = _windX[k]; vz = _windZ[k];
    }

    private float AirSpeed(int n, int i, int j)
    {
        int k = _airOf[n];
        if (k < 0) k = _airOf[n] = AirIndexOf(i, j);
        return _speeds[k];
    }

    private float AirSpeedAt(int i, int j) => _speeds[AirIndexOf(i, j)];

    /// <summary>A stable 0-to-1 from a cell's place: FNV-1a, not a random and not the salted string hash.</summary>
    private static float Hash01(int i, int j)
    {
        uint h = 2166136261u;
        h = (h ^ (uint)i) * 16777619u;
        h = (h ^ (uint)j) * 16777619u;
        h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12;
        return (h & 0xFFFFFF) / (float)0x1000000;
    }
}
