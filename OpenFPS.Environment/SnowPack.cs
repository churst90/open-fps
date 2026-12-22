using OpenFPS.Materials;

namespace OpenFPS.Environment;

// Snow lying on the ground (docs/SNOW_AND_TRACTION.md 2): what has fallen, how dense it has settled, the melt
// water it holds and the ice a refreeze has made, each by its published law. Worked out on the server and sent
// to every client (WorldStateUpdate.Snow), as the road water is, so a player who arrives after a snowfall finds
// what fell. Every cell of a bed has had the same weather, so the pack is one column a bed; where snow cannot lie
// (under a roof, on water) is read at the place, and what wheels and feet press is each cell's own (SnowTracks).

/// <summary>Where snow lies, as the pack keeps it: open ground (and roofs, lawns, pavements), and the roads,
/// which have their two stand-ins (<see cref="SnowPack"/>).</summary>
public enum SnowBed { Open, Road }

/// <summary>The laws, as pure functions: nothing here keeps state.</summary>
public static class SnowLaw
{
    /// <summary>The density of ice, kg/m³.</summary>
    public const float IceDensity = 917f;

    /// <summary>
    /// The density of new snow, kg/m³, from the air's temperature (°C): 67.9 + 51.3 exp(T / 2.59) (Hedstrom and
    /// Pomeroy 1998, Hydrol. Process. 12, 1611-1625). About 70 at -10 °C, the fluffy kind, and 119 at 0 °C. The
    /// fit is for snow falling below freezing, so warmer air is read as 0 °C.
    /// </summary>
    public static float FreshDensity(float celsius) => 67.9f + 51.3f * MathF.Exp(MathF.Min(0f, celsius) / 2.59f);

    /// <summary>The degree-day factor for snow, mm of water a day for each degree above 0 °C: the middle of
    /// the 3 to 5 that Hock (2003, J. Hydrology 282, 104-115, table 1) gathers for snow.</summary>
    public const float DegreeDayMmPerDay = 4f;

    /// <summary>
    /// The snow melted, mm of water an hour: the degree-day law above 0 °C, and the heat rain carries in, its
    /// water cooling to 0 °C, c_w T / L_f = 4186 T / 334000 mm for each mm of rain.
    /// </summary>
    public static float MeltMmPerHour(float celsius, float rainMmPerHour)
    {
        if (!(celsius > 0f)) return 0f;
        return DegreeDayMmPerDay * celsius / 24f + MathF.Max(0f, rainMmPerHour) * celsius * (4186f / 334000f);
    }

    /// <summary>HBV's refreezing coefficient: melt water held in the pack refreezes at this share of the
    /// degree-day rate below 0 °C (Bergström 1976, SMHI RHO 7; Seibert's HBV-light takes 0.05).</summary>
    public const float RefreezeShare = 0.05f;

    /// <summary>The held melt water refrozen, mm of water an hour, in air at <paramref name="celsius"/>.</summary>
    public static float RefreezeMmPerHour(float celsius)
        => celsius < 0f ? RefreezeShare * DegreeDayMmPerDay * -celsius / 24f : 0f;

    /// <summary>The melt water snow holds before it drains, as a share of the snow's volume: about 5 %
    /// (Colbeck 1972's irreducible saturation, the figure SNTHERM and HBV take).</summary>
    public const float LiquidHoldShare = 0.05f;

    /// <summary>
    /// How fast snow settles, the fractional growth of its density a second (1/ρ dρ/dt): Anderson's (1976, NOAA
    /// Tech. Memo. NWS HYDRO-17) two terms, with the constants the Community Land Model takes (Oleson et al.
    /// 2013, NCAR/TN-503+STR, 7.6). Destructive metamorphism, the new crystals rounding, fast while the snow is
    /// light: c3 c1 c2 exp(-c4 (0 °C - T)), c3 = 2.777e-6 /s, c4 = 0.04 /K, c1 = exp(-0.046 (ρ - 100)) over 100
    /// kg/m³, c2 = 2 when wet. And settling under the snow's own weight: P / η, η = η0 exp(c5 (0 °C - T) + c6 ρ),
    /// η0 = 9e5 kg s/m², c5 = 0.08 /K, c6 = 0.023 m³/kg, with P the mass over the depth's middle in kg/m², as CLM
    /// takes it (<paramref name="overburdenKgPerM2"/>).
    /// </summary>
    public static float CompactionPerSecond(float density, float celsius, float overburdenKgPerM2, bool wet)
    {
        float cold = MathF.Max(0f, -celsius);
        float c1 = density > 100f ? MathF.Exp(-0.046f * (density - 100f)) : 1f;
        float c2 = wet ? 2f : 1f;
        float destructive = 2.777e-6f * c1 * c2 * MathF.Exp(-0.04f * cold);
        float viscosity = 9e5f * MathF.Exp(0.08f * cold + 0.023f * density);
        float overburden = MathF.Max(0f, overburdenKgPerM2) / viscosity;
        return destructive + overburden;
    }
}

/// <summary>
/// One bed's snow: the snow's water (mm, kg/m²), its density, the melt water it holds and the ice a refreeze
/// has made, each mm of water.
/// </summary>
public struct SnowColumn
{
    public float SnowMm;
    public float Density;
    public float LiquidMm;
    public float IceMm;

    /// <summary>How deep it lies, mm: the snow at its density and the ice at ice's.</summary>
    public readonly float DepthMm => (SnowMm > 0f && Density > 0f ? SnowMm * 1000f / Density : 0f) + IceMm * 1000f / SnowLaw.IceDensity;

    /// <summary>Nothing lying, frozen or wet.</summary>
    public readonly bool Bare => !(SnowMm > 0f) && !(IceMm > 0f) && !(LiquidMm > 0f);

    /// <summary>
    /// <paramref name="hours"/> of the weather: snow and rain falling (mm of water an hour) in air at
    /// <paramref name="celsius"/>. Gives back the water that left through the bottom, mm: the melt and the rain
    /// the snow could not hold.
    /// </summary>
    public float Step(float snowMmPerHour, float rainMmPerHour, float celsius, float hours)
    {
        float fresh = snowMmPerHour * hours;
        if (fresh > 0f)
        {
            // The new snow's volume added to the old: the pack's density is the mix.
            float volume = (SnowMm > 0f ? SnowMm / Density : 0f) + fresh / SnowLaw.FreshDensity(celsius);
            SnowMm += fresh;
            Density = SnowMm / volume;
        }
        LiquidMm += rainMmPerHour * hours;

        // Melt from the snow first, then from the ice under it.
        float melt = SnowLaw.MeltMmPerHour(celsius, rainMmPerHour) * hours;
        float fromSnow = MathF.Min(melt, SnowMm);
        SnowMm -= fromSnow;
        float fromIce = MathF.Min(melt - fromSnow, IceMm);
        IceMm -= fromIce;
        LiquidMm += fromSnow + fromIce;

        // Settled before it drains: what it holds is a share of the depth it has now.
        if (SnowMm > 0f)
        {
            // The snow's mass over the middle of its depth, the ice and water on it too.
            float overburden = 0.5f * SnowMm + IceMm + LiquidMm;
            float rate = SnowLaw.CompactionPerSecond(Density, MathF.Min(0f, celsius), overburden, LiquidMm > 0.01f * SnowMm);
            Density = MathF.Min(SnowLaw.IceDensity, Density * MathF.Exp(rate * hours * 3600f));
        }
        else Density = 0f;

        // What the snow cannot hold drains; what it holds refreezes in the cold.
        float holds = SnowLaw.LiquidHoldShare * (SnowMm > 0f ? SnowMm * 1000f / Density : 0f);
        float drained = MathF.Max(0f, LiquidMm - holds);
        LiquidMm -= drained;
        float frozen = MathF.Min(LiquidMm, SnowLaw.RefreezeMmPerHour(celsius) * hours);
        LiquidMm -= frozen;
        IceMm += frozen;

        return drained;
    }

    internal void Sanitise()
    {
        SnowMm = Sane(SnowMm); LiquidMm = Sane(LiquidMm); IceMm = Sane(IceMm);
        Density = SnowMm > 0f ? Math.Clamp(Sane(Density), SnowLaw.FreshDensity(-40f), SnowLaw.IceDensity) : 0f;
    }

    private static float Sane(float v) => float.IsFinite(v) ? MathF.Max(0f, v) : 0f;
}

/// <summary>
/// A map's snow, a column for each bed (<see cref="SnowBed"/>), stepped by the server in the map's weather.
///
/// The roads have two stand-ins, named as such until what they stand for is modelled. The ground's heat: no
/// ground temperature is kept, so the first <see cref="WarmRoadMm"/> of water to land on a bare road melts, and
/// the road warms again once it is bare in air above freezing. The ploughs (Cody's decision 3, 2026-12-10): a
/// road is cleared a day after its deepest, the snow taken away at a day's share of the most it has held.
/// </summary>
public sealed class SnowPack
{
    /// <summary>The water a bare road's warmth melts before snow lies on it, mm: a stand-in for a ground temperature.</summary>
    public const float WarmRoadMm = 2f;
    /// <summary>How long the stand-in ploughs take to clear a road, hours.</summary>
    public const float RoadClearedHours = 24f;
    /// <summary>The longest step taken at once, seconds; a longer one is taken in steps this long.</summary>
    public const float StepSeconds = 600f;
    /// <summary>The most weather one call catches up, seconds: a week.</summary>
    public const float MostSeconds = 7f * 86400f;

    private SnowColumn _open, _road;
    private float _roadWarmthMm = WarmRoadMm;
    private float _roadPeakMm;

    /// <summary>A bed's snow.</summary>
    public SnowColumn this[SnowBed bed] => bed == SnowBed.Road ? _road : _open;

    /// <summary>The water that left the bottom of each bed in the last step, mm/h: the rain that fell through,
    /// and the melt. With no snow lying it is the rain.</summary>
    public float OpenOutflowMmPerHour { get; private set; }
    public float RoadOutflowMmPerHour { get; private set; }

    /// <summary>
    /// Advances the snow by <paramref name="dt"/> seconds: snow and rain falling (mm of water an hour) in air at
    /// <paramref name="celsius"/>.
    /// </summary>
    public void Step(float snowMmPerHour, float rainMmPerHour, float celsius, float dt)
    {
        float s = float.IsFinite(snowMmPerHour) ? MathF.Max(0f, snowMmPerHour) : 0f;
        float r = float.IsFinite(rainMmPerHour) ? MathF.Max(0f, rainMmPerHour) : 0f;
        float t = float.IsFinite(celsius) ? celsius : 0f;
        if (!(dt > 0f)) return;
        dt = MathF.Min(dt, MostSeconds);
        // No snow and none lying: the rain passes straight through, to the ulp.
        if (s == 0f && _open.Bare && _road.Bare)
        {
            OpenOutflowMmPerHour = RoadOutflowMmPerHour = r;
            if (t > 0f) _roadWarmthMm = WarmRoadMm;
            return;
        }
        float open = 0f, road = 0f;
        for (float left = dt; left > 0f; left -= StepSeconds)
        {
            float hours = MathF.Min(left, StepSeconds) / 3600f;
            open += _open.Step(s, r, t, hours);
            road += StepRoad(s, r, t, hours);
        }
        float total = dt / 3600f;
        OpenOutflowMmPerHour = open / total;
        RoadOutflowMmPerHour = road / total;
    }

    private float StepRoad(float snowMmPerHour, float rainMmPerHour, float celsius, float hours)
    {
        // The road's warmth melts what lands until it is spent.
        float landing = snowMmPerHour * hours;
        float warmed = MathF.Min(landing, _roadWarmthMm);
        _roadWarmthMm -= warmed;
        float drained = _road.Step((landing - warmed) / hours, rainMmPerHour, celsius, hours) + warmed;

        // The ploughs: a day's share of the deepest it has been, snow then ice.
        float lying = _road.SnowMm + _road.IceMm;
        _roadPeakMm = MathF.Max(_roadPeakMm, lying);
        float cleared = MathF.Min(lying, _roadPeakMm / RoadClearedHours * hours);
        float fromSnow = MathF.Min(cleared, _road.SnowMm);
        _road.SnowMm -= fromSnow;
        _road.IceMm = MathF.Max(0f, _road.IceMm - (cleared - fromSnow));
        if (!(_road.SnowMm > 0f)) { _road.SnowMm = 0f; _road.Density = 0f; }
        if (!(_road.SnowMm + _road.IceMm > 0f))
        {
            _roadPeakMm = 0f;
            if (celsius > 0f) _roadWarmthMm = WarmRoadMm;
        }
        return drained;
    }

    // ── On the wire ─────────────────────────────────────────────────────────────────────────────

    private const int Length = 10;

    /// <summary>The whole state, for WorldStateUpdate.Snow: each bed's four numbers, the road's warmth and its deepest.</summary>
    public float[] Save() => new[]
    {
        _open.SnowMm, _open.Density, _open.LiquidMm, _open.IceMm,
        _road.SnowMm, _road.Density, _road.LiquidMm, _road.IceMm,
        _roadWarmthMm, _roadPeakMm,
    };

    /// <summary>The state as a server sent it. A short or missing array (an older server) is no snow.</summary>
    public void Load(float[]? a)
    {
        if (a == null || a.Length < Length)
        {
            _open = default; _road = default; _roadWarmthMm = WarmRoadMm; _roadPeakMm = 0f;
            return;
        }
        _open = new SnowColumn { SnowMm = a[0], Density = a[1], LiquidMm = a[2], IceMm = a[3] };
        _road = new SnowColumn { SnowMm = a[4], Density = a[5], LiquidMm = a[6], IceMm = a[7] };
        _open.Sanitise(); _road.Sanitise();
        _roadWarmthMm = float.IsFinite(a[8]) ? Math.Clamp(a[8], 0f, WarmRoadMm) : WarmRoadMm;
        _roadPeakMm = float.IsFinite(a[9]) ? MathF.Max(0f, a[9]) : 0f;
    }
}

/// <summary>
/// What the ground is where snow lies (docs/SNOW_AND_TRACTION.md 2): over <see cref="LiesFromMm"/> the top
/// material is Snow, or Ice where the ice outweighs the snow; under it the ground's own material answers. Which bed
/// a surface is decides which column it reads. Whether the sky reaches the spot is the reader's, from its own rays.
/// </summary>
public static class SnowGround
{
    /// <summary>The depth from which snow is the surface, mm: under a centimetre it only dusts the ground.</summary>
    public const float LiesFromMm = 10f;

    /// <summary>How far up a reader looks for a roof, metres: nothing stands over a street higher than this, and a
    /// longer ray finds only sky.</summary>
    public const float SkyMetres = 100f;

    /// <summary>The bed a surface belongs to: a carriageway's asphalt is the road, which the ploughs clear;
    /// everything else (pavements, lawns, roofs) is open ground.</summary>
    public static SnowBed BedOf(string? material) => AcousticRegistry.IsCarriageway(material) ? SnowBed.Road : SnowBed.Open;

    /// <summary>Whether a surface is snow or ice lying: what buries the leaves.</summary>
    public static bool IsSnow(string? material) => AcousticRegistry.IsFrozen(material);

    /// <summary>The top material of a column, or null where too little lies to be the surface.</summary>
    public static string? Top(in SnowColumn column)
        => column.DepthMm >= LiesFromMm ? (column.IceMm > column.SnowMm ? "Ice" : "Snow") : null;
}

/// <summary>
/// The top of the snow on each bed, swapped whole into a world's weather (WorldWeather.Snow) so a reader on another
/// thread never sees one bed of one broadcast and the other of the next.
/// </summary>
public sealed class SnowLying
{
    /// <summary>Nothing lying anywhere.</summary>
    public static readonly SnowLying None = new(null, null, null);

    /// <summary>Each bed's top material, or null where none is the surface.</summary>
    public readonly string? Open, Road;

    /// <summary>What wheels and feet have pressed (step 3), read at a place; null where nothing keeps it.</summary>
    public readonly SnowTracks? Tracks;

    private SnowLying(string? open, string? road, SnowTracks? tracks) { Open = open; Road = road; Tracks = tracks; }

    /// <summary>Whether snow or ice is the surface anywhere: without it no reader casts a ray.</summary>
    public bool Any => Open != null || Road != null;

    /// <summary>What lies on a pack's beds, pressed as <paramref name="tracks"/> keeps it; <paramref name="last"/> again
    /// when nothing changed, so nothing is made.</summary>
    public static SnowLying Of(SnowPack pack, SnowLying? last = null, SnowTracks? tracks = null)
    {
        string? open = SnowGround.Top(pack[SnowBed.Open]), road = SnowGround.Top(pack[SnowBed.Road]);
        if (open == null && road == null) return None;
        return last != null && last.Open == open && last.Road == road && last.Tracks == tracks ? last : new SnowLying(open, road, tracks);
    }

    /// <summary>What lies on <paramref name="material"/> under the open sky, or null: water takes none.</summary>
    public string? On(string? material)
        => !Any || AcousticRegistry.IsLiquid(material) ? null : SnowGround.BedOf(material) == SnowBed.Road ? Road : Open;

    /// <summary>What lies on <paramref name="material"/> under the open sky at (<paramref name="x"/>, <paramref name="z"/>),
    /// or null: the bed's top, or Ice where the snow pressed there has refrozen (<see cref="SnowTracks.TopAt"/>).</summary>
    public string? At(string? material, float x, float z)
        => On(material) is not { } top ? null : Tracks is { } tracks ? tracks.TopAt(SnowGround.BedOf(material), x, z, top) : top;

    /// <summary>The loose snow on <paramref name="material"/> under the open sky at (<paramref name="x"/>,
    /// <paramref name="z"/>), metres deep and kg/m³ (<see cref="SnowTracks.LooseAt"/>): none where nothing lies, where
    /// ice is the top, or where no tracks are kept.</summary>
    public (float Metres, float Density) LooseAt(string? material, float x, float z)
        => On(material) == null || Tracks is not { } tracks ? (0f, 0f) : tracks.LooseAt(SnowGround.BedOf(material), x, z);
}
