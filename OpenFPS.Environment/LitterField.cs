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

/// <summary>A thing's wheels on dry leaves now (<see cref="LitterField.Roll"/>): where they are, weighted by what each
/// presses, how far they spread about that (the root mean square, m), and the covered ground they press a second, m²/s:
/// each wheel's tread width times its speed times the cover under it.</summary>
public readonly record struct TreadContact(int Id, Vector3 At, float SpreadMetres, float CoveredSquareMetresPerSecond, double Time);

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

    /// <summary>The pieces a mover's way over one step is cut into, s: a car at 15 m/s goes 3 m in one, under half
    /// a cell, so no cell it passes is stepped over.</summary>
    public const float MoverSubstepSeconds = 0.2f;

    /// <summary>How far apart a cell is read under a mover's air, m: a bus's side gust over the lightest litter
    /// reaches a metre or two past its side, a quarter of a cell.</summary>
    public const float StirPointMetres = 2f;

    /// <summary>The share of the dry leaves under a tread broken at a pass (docs/SNOW_AND_TRACTION.md 3), so they no
    /// longer lie as a layer. Unsourced: a car tyre presses at about 200 kPa, far past what a dry lamina takes, and half
    /// the strip's top layer is taken as broken, the rest pressed in among the pieces. A car crossing a cell, four 0.2 m
    /// treads over 8 m, presses a tenth of its ground and takes 5 % of its cover: a lane shows after a few dozen cars.</summary>
    public const float CrushSharePerPass = 0.5f;

    /// <summary>The share of a strip's dry leaves a tread throws up behind it, at a speed well over their threshold: the
    /// tread leaving the contact drags the air at the ground at its own speed, so it lifts by the air's law
    /// (<see cref="Excess"/>) with the tread's speed for the air's. Unsourced: most leaves under a tyre are pressed, not
    /// lifted; a quarter are those its edges and its wake flick up.</summary>
    public const float ThrowSharePerPass = 0.25f;

    /// <summary>How long a thing's contact with dry leaves is heard after its last roll found any, s: a few frames, so a
    /// thing that has left the leaves, or the world, falls silent.</summary>
    public const float ContactSeconds = 0.25f;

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

    /// <summary>A cell a mover's air reached this step: the seconds of lift it gave, weighted by the excess over
    /// the threshold as the step weighs the weather's, the pieces of the step it was read in, and its push.</summary>
    private struct Stir { public float Lift; public int Pieces; public float PushX, PushZ; }
    private readonly Dictionary<int, Stir> _stirs = new();
    /// <summary>The strongest mover's air over each cell in one piece of the step: its excess and push.</summary>
    private readonly Dictionary<int, (float Excess, float PushX, float PushZ)> _piece = new();
    private readonly AirField _moverAir = new(AirField.SeedOf("litter"));

    /// <summary>The ground the treads pressed in a cell since the last step, m², and the share of it they threw.</summary>
    private struct Pass { public float Pressed, Thrown; }
    private struct Tread { public float X, Z; public double Time; }
    // Rolls come from the tick or the frame while a step runs off it: they gather under the lock and the step takes
    // them whole, swapping in the spare.
    private readonly object _rollLock = new();
    private Dictionary<int, Pass> _passes = new(), _spare = new();
    private readonly Dictionary<long, Tread> _treads = new();
    private readonly Dictionary<int, TreadContact> _contacts = new();
    private readonly List<long> _staleTreads = new();
    private readonly List<int> _staleContacts = new();
    private double _latestRoll = double.NegativeInfinity;

    /// <summary>The cells that hold litter (or litter aloft), so a step walks the cover and not the map.</summary>
    public int LitterCells => _litter.Count;

    /// <summary>How much cover lifted this step and how much settled, summed over the cells: the rate the
    /// rustle is heard at.</summary>
    public float LiftedLastStep { get; private set; }
    public float LandedLastStep { get; private set; }

    /// <summary>How much of the layer is in the air now, as the sum of the cells' aloft shares.</summary>
    public float AloftTotal { get; private set; }

    /// <summary>How much cover the treads threw up and how much they broke this step, summed over the cells.</summary>
    public float ThrownLastStep { get; private set; }
    public float CrushedLastStep { get; private set; }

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
    /// family) that is not a road's carriageway, nor snow or ice, which bury it. Leaves on a pavement, a road or a
    /// floor indoors are not built yet, so there the ground's own material stands.</summary>
    public static bool LiesOn(string? material)
        => !string.IsNullOrEmpty(material) && AcousticRegistry.GetProperties(material).Family == "ground"
           && !AcousticRegistry.IsCarriageway(material) && !SnowGround.IsSnow(material);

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
    /// downwind and the set down. <paramref name="air"/> is read for the weather at each 64 m (null reads
    /// the weather's field alone); <paramref name="movers"/> are the bodies moving near the layer as they
    /// stand at <paramref name="seconds"/>, whose air is read cell by cell along the way each came over the step
    /// (<see cref="StirFrom"/>): a bus lifts the leaves at the kerb behind it. Deterministic: no clock but the
    /// moment passed in, no random.
    /// </summary>
    public void Step(WindWeather weather, AirWorld? air, double seconds, float dt = 1f, float rainMmPerHour = 0f,
                     IReadOnlyList<AirMover>? movers = null)
    {
        LiftedLastStep = LandedLastStep = ThrownLastStep = CrushedLastStep = 0f;
        CellsLiftedLastStep = CellsLandedLastStep = 0;
        var passes = TakePasses();
        if (_litter.Count == 0) { AloftTotal = 0f; return; }
        if (!(dt > 0f)) { passes.Clear(); return; }
        bool raining = rainMmPerHour >= 0.05f;

        ReadAir(weather, air, seconds);
        StirFrom(movers, dt);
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

            bool dry = _moisture[k] < WetShare;
            // Wet leaves under a tread are pressed flat and stay; dry ones break and are thrown.
            bool thrown = passes.Count > 0 && passes.Remove(k, out var pass) && dry && TreadsOver(k, pass) > 0f;
            if (_aloft[k] > 0f) anyAloft = true;
            int i = _litterI[n], j = _litterJ[n];
            float speed = AirSpeed(n, i, j);
            float threshold = _threshold[k];
            // A cell a mover's air reached is lifted by the seconds it gave, and the weather's for the rest of
            // the step; it does not settle in the step a body went by, nor in the step a tread threw its leaves.
            float lift = liftShare * Excess(speed, threshold);
            bool stirred = (_stirs.TryGetValue(k, out var stir) && stir.Lift > 0f) || thrown;
            if (stirred)
                lift = MathF.Min(1f, LiftSharePerSecond * (stir.Lift
                       + MathF.Max(0f, dt - stir.Pieces * dt / Pieces(dt)) * Excess(speed, threshold)));
            if (dry && lift > 0f && _cover[k] > 0f)
            {
                float take = MathF.Min(_cover[k], lift);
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
            else if (_aloft[k] > 0f && (!dry || (!stirred && speed < threshold * 0.85f)))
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
            if (_stirs.TryGetValue(k, out var push)) { vx += push.PushX / dt; vz += push.PushZ / dt; }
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

        passes.Clear();
        if (!anyAloft) { AloftTotal = 0f; return; }
        float aloft = 0f;
        for (int n = 0; n < _litter.Count; n++) aloft += _aloft[_litter[n]];
        AloftTotal = aloft;
    }

    private static float Excess(float speed, float threshold)
        => speed > threshold ? MathF.Min(1f, (speed - threshold) / MathF.Max(0.2f, threshold)) : 0f;

    private static int Pieces(float dt) => Math.Max(1, (int)MathF.Ceiling(dt / MoverSubstepSeconds - 1e-3f));

    /// <summary>
    /// The movers' air over the step, cell by cell: each mover is set back along its velocity to the middle of
    /// each piece of the step, and every litter cell its air can tip over (<see cref="AirField.Reaches"/> over the
    /// whole cell) reads the weather's coarse air plus that mover's air at the lift height over its own ground, at
    /// points <see cref="StirPointMetres"/> apart near the body and further apart where its wake has widened: a bus's
    /// air at the kerb reaches a metre or two, not a cell's middle, so a cell lifts by the share of its ground the
    /// air reaches. Where two movers' air crosses a cell, the stronger is taken rather than their sum: summing every
    /// mover at every point was 180 ms a step for twenty buses, and two wakes on one patch of kerb at once are rare.
    /// About a millisecond a mover a step.
    /// </summary>
    private void StirFrom(IReadOnlyList<AirMover>? movers, float dt)
    {
        _stirs.Clear();
        if (movers == null || movers.Count == 0) return;
        int pieces = Pieces(dt);
        float piece = dt / pieces;
        float halfDiagonal = CellMetres * 0.70711f;
        for (int p = 0; p < pieces; p++)
        {
            float back = dt - (p + 0.5f) * piece;
            _piece.Clear();
            for (int n = 0; n < movers.Count; n++)
            {
                _moverAir.Clear();
                _moverAir.Add(movers[n] with
                {
                    Centre = movers[n].Centre - new Vector3(movers[n].Velocity.X, 0f, movers[n].Velocity.Z) * back,
                });
                if (_moverAir.Count == 0) continue;
                var m = _moverAir.Movers[0];
                float reach = AirField.FeltWithin(m, 0.25f * DryThresholdMin);
                float ground = m.Centre.Y - 0.5f * m.Size.Y;
                float half = 0.5f * MathF.Max(m.Size.X, m.Size.Z);
                float narrow = 0.5f * MathF.Min(m.Size.X, m.Size.Z);
                int i0 = Math.Max(0, (int)MathF.Floor((m.Centre.X - reach - X0) / CellMetres));
                int i1 = Math.Min(NX - 1, (int)MathF.Floor((m.Centre.X + reach - X0) / CellMetres));
                int j0 = Math.Max(0, (int)MathF.Floor((m.Centre.Z - reach - Z0) / CellMetres));
                int j1 = Math.Min(NZ - 1, (int)MathF.Floor((m.Centre.Z + reach - Z0) / CellMetres));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        int k = j * NX + i;
                        if (_kind[k] == LitterKind.None) continue;
                        int a = AirIndexOf(i, j);
                        // Where the weather already lifts the cell, a body's air would add only a little more of what
                        // is moving anyway; reading it there out to 80 m in a gusty wind was most of the cost. The body
                        // is read where the weather alone leaves the leaves lying: there it can tip a cell over within
                        // the reach of the threshold less the weather (|w + d| is at most |w| + |d|), and never below
                        // a quarter of the threshold, under the gusts' own spread near it.
                        if (_speeds[a] >= _threshold[k]) continue;
                        float least = MathF.Max(0.25f * _threshold[k], _threshold[k] - _speeds[a]);
                        float x0 = X0 + i * CellMetres, z0 = Z0 + j * CellMetres;
                        var middle = new Vector3(x0 + 0.5f * CellMetres, ground + LiftHeightMetres, z0 + 0.5f * CellMetres);
                        if (!AirField.Reaches(m, middle, least, halfDiagonal)) continue;
                        // Points at half the air's own width there: the side gust's 2 m near the body, the wake's
                        // widening spread behind it, so a cell deep in the wake is read once rather than sixteen times.
                        float gap = MathF.Max(0f, Vector2.Distance(new Vector2(middle.X, middle.Z),
                                                                   new Vector2(m.Centre.X, m.Centre.Z)) - half - halfDiagonal);
                        float apart = MathF.Max(StirPointMetres, 0.5f * (narrow + 0.18f * gap));
                        int across = Math.Max(1, (int)MathF.Ceiling(CellMetres / apart - 1e-3f));
                        float step = CellMetres / across;
                        float excess = 0f, pushX = 0f, pushZ = 0f;
                        for (int v = 0; v < across; v++)
                            for (int u = 0; u < across; u++)
                            {
                                float x = x0 + (u + 0.5f) * step;
                                float z = z0 + (v + 0.5f) * step;
                                var point = new Vector3(x, ground + LiftHeightMetres, z);
                                var d = AirField.Reaches(m, point, least)
                                    ? _moverAir.VelocityOf(point)
                                    : Vector3.Zero;
                                float wx = _windX[a] + d.X, wz = _windZ[a] + d.Z;
                                excess += Excess(MathF.Sqrt(wx * wx + wz * wz), _threshold[k]);
                                pushX += d.X; pushZ += d.Z;
                            }
                        float points = across * across;
                        if (!(excess > 0f)) continue;
                        if (!_piece.TryGetValue(k, out var had) || excess / points > had.Excess)
                            _piece[k] = (excess / points, pushX / points, pushZ / points);
                    }
            }
            foreach (var (k, air) in _piece)
            {
                _stirs.TryGetValue(k, out var stir);
                stir.Lift += piece * air.Excess;
                stir.Pieces++;
                stir.PushX += piece * air.PushX;
                stir.PushZ += piece * air.PushZ;
                _stirs[k] = stir;
            }
        }
    }

    // ── Treads ──────────────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// A thing at <paramref name="position"/>, turned by <paramref name="rotation"/>, rolling its wheels (in its own frame,
    /// x right and z forward, as SnowFootprints gives them, each <paramref name="treads"/> metres wide) over the leaves at
    /// <paramref name="time"/>, s (docs/SNOW_AND_TRACTION.md 3): each wheel rolls over the cells between where it was last
    /// seen and where it is now, and the next step crushes and throws what it pressed (<see cref="CrushSharePerPass"/>,
    /// <see cref="ThrowSharePerPass"/>). Where its wheels are on dry leaves now is kept as its contact
    /// (<see cref="ContactsInto"/>). A jump (faster than SnowTracks.FastestMetresPerSecond) rolls nothing. A few
    /// dictionary reads a wheel: the server calls it every tick, a client every frame.
    /// </summary>
    public void Roll(int id, double time, Vector3 position, Quaternion rotation, ReadOnlySpan<Vector2> wheels, ReadOnlySpan<float> treads)
    {
        if (_litter.Count == 0) return;
        float rate = 0f, squares = 0f;
        var sum = Vector3.Zero;
        lock (_rollLock)
        {
            if (time > _latestRoll) _latestRoll = time;
            for (int w = 0; w < wheels.Length; w++)
            {
                var at = position + Vector3.Transform(new Vector3(wheels[w].X, 0f, wheels[w].Y), rotation);
                if (!float.IsFinite(at.X) || !float.IsFinite(at.Z)) continue;
                long key = ((long)id << 8) | (byte)w;
                if (_treads.TryGetValue(key, out var was))
                {
                    // The same sample again presses nothing more; a crawl under a millimetre waits to add up.
                    if (time <= was.Time) continue;
                    float dx = at.X - was.X, dz = at.Z - was.Z;
                    float d = MathF.Sqrt(dx * dx + dz * dz);
                    if (d <= 1e-3f) continue;
                    float seconds = (float)(time - was.Time);
                    if (d <= SnowTracks.FastestMetresPerSecond * seconds + CellMetres)
                    {
                        float width = w < treads.Length ? treads[w] : 0f;
                        float speed = d / seconds;
                        RollOver(was.X, was.Z, dx, dz, d, width, speed);
                        float presses = width * speed * DryCoverAt(at.X, at.Z);
                        if (presses > 0f)
                        {
                            rate += presses;
                            sum += at * presses;
                            squares += presses * (at.X * at.X + at.Z * at.Z);
                        }
                    }
                }
                _treads[key] = new Tread { X = at.X, Z = at.Z, Time = time };
            }
            if (rate > 0f)
            {
                var middle = sum / rate;
                float spread = MathF.Sqrt(MathF.Max(0f, squares / rate - (middle.X * middle.X + middle.Z * middle.Z)));
                _contacts[id] = new TreadContact(id, middle, spread, rate, time);
            }
        }
    }

    /// <summary>The end of a round of rolls at <paramref name="time"/>: contacts not renewed in <see cref="ContactSeconds"/>
    /// are let go, so a thing that left the leaves or the world is no longer heard on them.</summary>
    public void Rolled(double time)
    {
        lock (_rollLock)
        {
            if (_contacts.Count == 0) return;
            _staleContacts.Clear();
            foreach (var (id, c) in _contacts) if (time - c.Time > ContactSeconds) _staleContacts.Add(id);
            foreach (int id in _staleContacts) _contacts.Remove(id);
        }
    }

    /// <summary>The things on dry leaves now (<see cref="Roll"/>), copied into <paramref name="into"/>.</summary>
    public void ContactsInto(List<TreadContact> into)
    {
        into.Clear();
        lock (_rollLock) foreach (var (_, c) in _contacts) into.Add(c);
    }

    private float DryCoverAt(float x, float z)
        => TryAt(x, z, out var kind, out float cover, out _, out float moisture, out _)
           && kind == LitterKind.LeafLitter && moisture < WetShare ? cover : 0f;

    // A run of d metres over the cells under it, in pieces of half a cell, each piece pressing its middle's cell by the
    // tread's width times its length, and throwing what the tread's speed lifts there.
    private void RollOver(float x0, float z0, float dx, float dz, float d, float width, float speed)
    {
        if (!(width > 0f)) return;
        int pieces = (int)MathF.Ceiling(d / (0.5f * CellMetres));
        float pressed = width * d / pieces;
        for (int p = 0; p < pieces; p++)
        {
            float t = (p + 0.5f) / pieces;
            float x = x0 + dx * t, z = z0 + dz * t;
            if (x < X0 || z < Z0) continue;
            int i = (int)((x - X0) / CellMetres), j = (int)((z - Z0) / CellMetres);
            if (i >= NX || j >= NZ) continue;
            int k = j * NX + i;
            if (_kind[k] != LitterKind.LeafLitter) continue;
            _passes.TryGetValue(k, out var pass);
            pass.Pressed += pressed;
            pass.Thrown += pressed * ThrowSharePerPass * Excess(speed, _threshold[k]);
            _passes[k] = pass;
        }
    }

    // The passes since the last step, taken whole; treads not seen for SnowTracks.ForgetSeconds are forgotten.
    private Dictionary<int, Pass> TakePasses()
    {
        lock (_rollLock)
        {
            var taken = _passes;
            _passes = _spare;
            _spare = taken;
            if (_treads.Count > 0)
            {
                _staleTreads.Clear();
                foreach (var (key, t) in _treads) if (_latestRoll - t.Time > SnowTracks.ForgetSeconds) _staleTreads.Add(key);
                foreach (long key in _staleTreads) _treads.Remove(key);
            }
            return taken;
        }
    }

    /// <summary>A dry cell's passes: the share they threw goes aloft, behind the tread, and of the rest they pressed
    /// <see cref="CrushSharePerPass"/> is broken. Returns the cover thrown.</summary>
    private float TreadsOver(int k, in Pass pass)
    {
        float cover = _cover[k];
        if (!(cover > 0f)) return 0f;
        float ground = CellMetres * CellMetres;
        float thrownShare = MathF.Min(1f, pass.Thrown / ground);
        float crushedShare = MathF.Min(1f - thrownShare, CrushSharePerPass * MathF.Max(0f, pass.Pressed - pass.Thrown) / ground);
        float thrown = cover * thrownShare, crushed = cover * crushedShare;
        float left = MathF.Max(0f, cover - thrown - crushed);
        _cover[k] = left;
        _depth[k] *= left / cover;
        _aloft[k] += thrown;
        ThrownLastStep += thrown;
        CrushedLastStep += crushed;
        return thrown;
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
