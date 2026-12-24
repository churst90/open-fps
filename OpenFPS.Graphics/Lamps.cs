using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// A light fitting (docs/GRAPHICS.md, stage 3 step 6): the lumens it sends out, its colour temperature, and the cone
/// they leave in. Inside the inner half-angle the intensity is the axis's; between the inner and the outer it falls as
/// Filament's spot light falls (the square of a linear ramp in the cosine), and past the outer there is none, as a
/// cut-off fitting sends nothing up. All the lumens leave inside the cone, so the axis's candela follow from them.
/// </summary>
public sealed class Luminaire
{
    public double Lumens { get; }
    public double Kelvin { get; }
    public double InnerDegrees { get; }
    public double OuterDegrees { get; }

    // Worked out once: every lux the layouts and the lamp choice count passes through them.
    private readonly double _cosInner, _cosOuter, _rampWidth;

    public Luminaire(double lumens, double kelvin, double innerDegrees, double outerDegrees)
    {
        Lumens = lumens;
        Kelvin = kelvin;
        InnerDegrees = innerDegrees;
        OuterDegrees = outerDegrees;
        _cosInner = Math.Cos(innerDegrees * Math.PI / 180.0);
        _cosOuter = Math.Cos(outerDegrees * Math.PI / 180.0);
        _rampWidth = Math.Max(_cosInner - _cosOuter, 1e-4);
        Candela = lumens / (2.0 * Math.PI * ((1.0 - _cosInner) + (_cosInner - _cosOuter) / 3.0));
        FalloffMetres = Math.Sqrt(Candela / Lamp.FadeLux);
    }

    /// <summary>
    /// The intensity along the axis, candela: the lumens over the profile's solid angle, which is
    /// 2 pi ((1 - cos inner) + (cos inner - cos outer) / 3) for the squared ramp.
    /// </summary>
    public double Candela { get; }

    /// <summary>The same fitting sending out other lumens.</summary>
    public Luminaire WithLumens(double lumens) => new(lumens, Kelvin, InnerDegrees, OuterDegrees);

    /// <summary>The share of the axis's intensity at an angle whose cosine from the axis is given: Filament's own.</summary>
    public double Profile(double cosFromAxis)
    {
        double ramp = Math.Clamp((cosFromAxis - _cosOuter) / _rampWidth, 0.0, 1.0);
        return ramp * ramp;
    }

    /// <summary>
    /// How far the light is drawn, metres: where its axis's inverse square falls to <see cref="Lamp.FadeLux"/>, so
    /// it fades out under the moonlight rather than lighting the whole city in every frame.
    /// </summary>
    public double FalloffMetres { get; }
}

/// <summary>One lamp in the world, where its light leaves the fitting: the entity it belongs to, the point, the way the
/// fitting faces, what it is, and whether a photocell switches it.</summary>
public readonly record struct Lamp(int Id, Vector3 At, Vector3 Axis, Luminaire Fitting, bool Photocell)
{
    /// <summary>A room's panel (not a street light or a garage panel): its light can leave its room only through the room's openings.</summary>
    public bool Building { get; init; }
    /// <summary>The illuminance a lamp's light is cut off at, lux: a tenth of a lux, under a full moon's quarter.</summary>
    public const double FadeLux = 0.1;

    /// <summary>
    /// How far the light reaches before its cone lands on something, metres, once <see cref="LampField"/> has cast for
    /// it; 0 until then.
    /// </summary>
    public double LandingMetres { get; init; }

    /// <summary>
    /// How far the light is drawn, metres: the fitting's inverse-square cut, or less where the cone lands on the world
    /// short of it (<see cref="LampField.Reach"/>). Filament gives a spot light to every screen tile its cone crosses
    /// out to here, below the ground as well as above, and shades it in each; past where the cone lands that is all
    /// cost and no light.
    /// </summary>
    public double FalloffMetres => LandingMetres > 0.0 ? Math.Min(LandingMetres, Fitting.FalloffMetres) : Fitting.FalloffMetres;

    /// <summary>
    /// How far along its axis the light lands on something, metres, once <see cref="LampField"/> has cast for it; 0
    /// until then or when it lands on nothing, and the pool is taken at the fitting.
    /// </summary>
    public double AxisMetres { get; init; }

    /// <summary>The outward normal of the face the axis lands on, once cast for; zero until then (the pool is taken as level, normal up).</summary>
    public Vector3 PoolNormal { get; init; }

    /// <summary>The landed surface's reflectance from its material, once cast for; 0 until then, when <see cref="StreetAlbedo"/> stands in.</summary>
    public double PoolAlbedo { get; init; }

    /// <summary>
    /// The reflectance taken for a pool whose surface is not known: worn asphalt and weathered concrete, 0.1 to 0.3
    /// (CIE 144:2001 road surface reflection tables; IES Lighting Handbook, pavement reflectances), their middle 0.2.
    /// </summary>
    public const double StreetAlbedo = 0.2;

    /// <summary>
    /// What the pool sends to <paramref name="eye"/>, lux, as a meter facing the view reads it: a matt pool of reflectance
    /// rho under all the lamp's lumens sends rho times lumens times the cosine at the pool over pi d squared, the cosine
    /// being how squarely the pool faces the eye (a floor 5 to 15 m off, seen from 1.8 m up, is at a grazing angle). The
    /// eye's own cosine is left out: the meter faces the view. <see cref="PoolFacing"/>, white and head-on, ranks lamps.
    /// A pool close by fills the view and sends no more than its own exitance, rho times the light at its middle, however
    /// near: a lit wall a metre off is not a point (12-13: a walled-in eye beside a lit wall).
    /// </summary>
    public double PoolToEye(Vector3 eye)
    {
        var pool = Pool;
        var to = eye - pool;
        double d2 = Math.Max(to.LengthSquared(), 1e-2);
        var normal = PoolNormal.LengthSquared() > 0f ? PoolNormal : Vector3.UnitY;
        double cos = Math.Max(0.0, Vector3.Dot(normal, to) / Math.Sqrt(d2));
        double rho = PoolAlbedo > 0.0 ? PoolAlbedo : StreetAlbedo;
        double far = rho * Fitting.Lumens * cos / (Math.PI * d2);
        // Uncast, the pool is taken at the fitting, where there is no surface to light.
        return AxisMetres > 0.0 ? Math.Min(far, rho * Illuminance(pool, normal)) : far;
    }

    /// <summary>The middle of the pool of light the lamp throws: where its axis lands, or the fitting before it is cast.</summary>
    public Vector3 Pool => AxisMetres > 0.0 ? At + Vector3.Normalize(Axis) * (float)AxisMetres : At;

    /// <summary>
    /// What the lamp's pool sends to <paramref name="eye"/>, lux: all its lumens land there, and a white matt pool seen
    /// from d metres puts lumens over pi d squared on the eye. A downlight lights the floor the eye sees though its
    /// cone never reaches the eye, so the picture ranks lamps by this, not by the light on the eye.
    /// </summary>
    public double PoolFacing(Vector3 eye)
        => Fitting.Lumens / (Math.PI * Math.Max(Vector3.DistanceSquared(eye, Pool), 1e-2));

    /// <summary>
    /// The lamp's direct illuminance on a surface at <paramref name="point"/> facing <paramref name="normal"/>, lux,
    /// with nothing in the way: intensity times the cosine of incidence over the square of the distance, cut off as
    /// Filament cuts it, (1 - (d/r)^4)^2 (its square falloff window).
    /// </summary>
    public double Illuminance(Vector3 point, Vector3 normal)
    {
        Vector3 to = point - At;
        double d2 = Math.Max(to.LengthSquared(), 1e-4);
        double d = Math.Sqrt(d2);
        double cosOut = Vector3.Dot(to, Axis) / d;
        double cosIn = -Vector3.Dot(to, normal) / d;
        if (cosOut <= 0.0 || cosIn <= 0.0) return 0.0;
        double r = FalloffMetres;
        double window = Math.Clamp(1.0 - d2 * d2 / (r * r * r * r), 0.0, 1.0);
        return Fitting.Candela * Fitting.Profile(cosOut) * cosIn / d2 * window * window;
    }

    /// <summary>The illuminance on a surface facing the lamp, lux: what an incident meter pointed at it reads.</summary>
    public double IlluminanceFacing(Vector3 point)
    {
        Vector3 to = point - At;
        float d = to.Length();
        return d > 1e-3f ? Illuminance(point, -to / d) : 0.0;
    }
}

/// <summary>
/// The lamps the generators place (docs/GRAPHICS.md 7.1, stage 3 step 6), keyed by the prefab id the client already
/// has for every entity, so lamps need nothing new on the wire.
/// <para>
/// Street lights follow IS 1944 (Parts I and II), 1970, "Code of practice for lighting of public thoroughfares", free
/// from law.resource.org: Table 1's average levels on the carriageway (15 lux for group A2, main city streets; 4 for
/// B2, secondary roads with light traffic) and its minimum-to-average ratios (0.4, 0.3); 5.7's design at 1.33 times
/// the service level for a 75 percent maintenance factor; 8.1's arrangement from width against mounting height; 8.2's
/// mounting heights; 8.3's largest spacing, three times the height for cut-off fittings; and 8.4's overhang of at most a
/// quarter of the height. The fittings' lumens are not a catalogue's: each is the least, in steps of 500, that meets
/// the initial level at the standard's widest spacing (LampsTests checks both ways).
/// </para>
/// <para>
/// Rooms follow EN 12464-1 (2011)'s maintained illuminances and uniformities, read through DIALux's support pages and
/// Glamox's summary: one installation per room, laid out by <see cref="Layout"/>.
/// </para>
/// </summary>
public static class Lamps
{
    /// <summary>A street light: its prefab, the height its fitting hangs at, how far the arm carries it out over the
    /// road from the pole, and the fitting.</summary>
    public sealed record StreetLight(string PrefabId, float MountingMetres, float OverhangMetres, Luminaire Fitting)
    {
        /// <summary>The lens's size under the lantern, metres, across the arm and along it: what the picture draws
        /// (<see cref="LampFittings"/>). ESTIMATES, a road lantern's lens by its lumens.</summary>
        public float LensWidthMetres { get; init; } = 0.3f;
        public float LensLengthMetres { get; init; } = 0.6f;
    }

    /// <summary>
    /// A room's lighting installation: its prefab (a box that fills the room, floor to ceiling), the maintained
    /// illuminance and the uniformity its kind of room is given, and the height of the plane they are measured on.
    /// <paramref name="Fitting"/> is the panel it is laid with: <see cref="Panel"/> unless the kind names its own.
    /// </summary>
    public sealed record Installation(string PrefabId, string Kind, double Lux, double Uniformity, double WorkingPlaneMetres,
                                      Luminaire? Fitting = null)
    {
        /// <summary>The panel this installation is laid with.</summary>
        public Luminaire Panel => Fitting ?? Lamps.Panel;
    }

    /// <summary>
    /// The street fittings' cone, for both: an inner 60 degrees and an outer 75, so nothing leaves above 75 degrees,
    /// short of the 80 at which a cut-off fitting is held to a few candela per thousand lumens, and the light spreads
    /// along the road as a road fitting's does. At the widest spacings this gives 0.48 minimum to average on a main
    /// street and 0.47 on a residential one (LampsTests' half-metre grid), over IS 1944's 0.4 and 0.3.
    /// </summary>
    public const double StreetInnerDegrees = 60.0, StreetOuterDegrees = 75.0;

    /// <summary>
    /// The street fittings' colour, kelvin: the neutral white of today's LED road lanterns. ANSI C78.377 names 4000 K a nominal
    /// white (3985 +- 275 K); the American Medical Association's 2016 report on LED community lighting found the lanterns put up
    /// in the 2010s mostly 4000 to 5000 K and asked for 3000 K or less, which newer ones follow. 4000 K is the middle of
    /// what stands; the figures are from the documents, not checked against them in this session.
    /// </summary>
    public const double StreetKelvin = 4000.0;

    /// <summary>
    /// Main streets, group A2: 9 m, the bottom of the group A heights; the fitting 1 m out from a pole 0.5 m behind
    /// the kerb. A 12 m carriageway is wider than the height and narrower than 1.5 times it, so the lights stagger,
    /// 27 m apart along the centreline (3 times 9). 14 500 lm meets 20 lux initial, 15 in service.
    /// </summary>
    public static readonly StreetLight MainStreet = new("street_light", 9.0f, 1.0f,
        new Luminaire(14_500, StreetKelvin, StreetInnerDegrees, StreetOuterDegrees))
        { LensWidthMetres = 0.3f, LensLengthMetres = 0.6f };

    /// <summary>
    /// Residential streets, group B2: 7.5 m, the bottom of the group B heights (lower is allowed for residential roads,
    /// but no figure is given); the fitting 0.3 m out from a pole 0.3 m behind the kerb. A 7 m carriageway is no wider
    /// than the height, so the lights stand on one side, 22.5 m apart. 2 500 lm meets 5.3 lux initial, 4 in service.
    /// </summary>
    public static readonly StreetLight SideStreet = new("street_light_residential", 7.5f, 0.3f,
        new Luminaire(2_500, StreetKelvin, StreetInnerDegrees, StreetOuterDegrees))
        { LensWidthMetres = 0.2f, LensLengthMetres = 0.4f };

    /// <summary>
    /// A tunnel's roof fitting: its prefab, the interior level it is laid to (initial lux on the road, the overall and
    /// the longitudinal uniformity) and the fitting. The box the generator places is the fitting's own, touching the
    /// roof: its light leaves from the box's underside.
    /// </summary>
    public sealed record TunnelLight(string PrefabId, double Lux, double Uniformity, double LongitudinalUniformity, Luminaire Fitting)
    {
        /// <summary>The lens's size, metres, across the road and along it (an estimate: a 70 W lantern's).</summary>
        public float LensWidthMetres { get; init; } = 0.25f;
        public float LensLengthMetres { get; init; } = 0.5f;
    }

    /// <summary>
    /// The colour of a high-pressure sodium lamp, kelvin: Philips lists its SON-T 70 W at 2 100 K (its deluxe SON-T
    /// Comfort, 1987, 2 150 K), and tunnels were lit with it from the mid-1970s (docs/GRAPHICS.md, Tunnel lights).
    /// </summary>
    public const double TunnelKelvin = 2100.0;

    /// <summary>
    /// The city's road tunnel, class 2 of the draft European tunnel lighting standard at 50 km/h: 1.5 cd/m2 on the road
    /// in the interior zone, 0.4 overall and 0.6 longitudinal uniformity. On a road of reflectance 0.2
    /// (<see cref="Lamp.StreetAlbedo"/>) that is pi 1.5 / 0.2 = 23.6 lux in service, 31.4 initial at the street lights'
    /// 1.33. Two rows 6 m apart over the lane lines, 10 m apart along the road, the fittings 5.3 m up under the 5.5 m
    /// roof; 3 000 lm each, the least in steps of 500 that meets the level at that spacing (LampsTests, on the
    /// half-metre grid). The street lights' cone. Lit all day and night: no photocell.
    /// </summary>
    public static readonly TunnelLight Tunnel = new("tunnel_light", Math.PI * 1.5 / Lamp.StreetAlbedo * 1.33, 0.4, 0.6,
        new Luminaire(3_000, TunnelKelvin, StreetInnerDegrees, StreetOuterDegrees));

    /// <summary>The street lights, by prefab.</summary>
    public static readonly IReadOnlyList<StreetLight> StreetLights = new[] { MainStreet, SideStreet };

    /// <summary>
    /// The room fitting: a 600 mm LED panel of 3 600 lm, a common 36 W panel at 100 lm/W (an estimate), at 4000 K. Its
    /// cone is the widest Filament draws, which gives cos squared from the axis: a little narrower than a diffuser's
    /// Lambertian cos.
    /// </summary>
    public static readonly Luminaire Panel = new(3_600, 4000.0, 0.0, 89.0);

    /// <summary>
    /// The parking fitting: the same 600 mm panel at 1 000 lm, a 10 W LED at 100 lm/W (an estimate, as the room panel's).
    /// A car park's ceiling is 2.5 m, so the even grid its uniformity needs puts a panel every 5 m or so; at the room
    /// panel's 3 600 lm that grid gave 110 lux, which no lower target could bring down (the count is set by the
    /// uniformity, not the average), and a deck of albedo 0.51 drew 25 times brighter than the street.
    /// </summary>
    public static readonly Luminaire ParkingPanel = new(600, 4000.0, 0.0, 89.0);

    /// <summary>A panel's side, metres: no two can sit closer than this centre to centre.</summary>
    public const float PanelMetres = 0.6f;

    /// <summary>How far below the ceiling a panel's light leaves, metres: its own depth.</summary>
    public const float PanelDropMetres = 0.05f;

    /// <summary>
    /// The kinds of room lit, from EN 12464-1's tables (maintained lux, uniformity Uo). Offices are "writing, typing,
    /// reading, data processing", 500 and 0.60, on the desk plane; meeting rooms 500 and 0.60; archives 200 and 0.40;
    /// circulation areas and corridors 100 and 0.40 at the floor; stairs 150 at the floor; entrance halls 100; parking
    /// areas 75 (Glamox's summary, for those not open to the public: the 150 for public parking with many users waits
    /// until the garage has its comings and goings). Stairs and halls take the circulation row's 0.40. Parking is the
    /// exception, 30 lux at 0.33 (2026-12-14): a car park's own guidance is lower than the office tables, IES RP-20
    /// asking 0.2 to 2 foot-candles (2 to 20 lux) for parking and about 1 foot-candle (10 lux) at the dimmest point of
    /// a garage's deck, and at 75 to 110 lux a concrete deck of albedo 0.51 stood 25 times brighter than the street
    /// outside and drew as one cream sheet. 30 lux at 0.33 keeps the minimum at the 10 lux. The desk plane is the standard's reference height, 0.75 m.
    /// </summary>
    public static readonly IReadOnlyList<Installation> Installations = new[]
    {
        new Installation("lights_office", "office", 500, 0.60, 0.75),
        new Installation("lights_meeting", "meeting room", 500, 0.60, 0.75),
        new Installation("lights_archive", "archive", 200, 0.40, 0.75),
        new Installation("lights_corridor", "corridor", 100, 0.40, 0.0),
        new Installation("lights_stairs", "stairs", 150, 0.40, 0.0),
        new Installation("lights_hall", "entrance hall", 100, 0.40, 0.0),
        new Installation("lights_parking", "parking", 18, 0.5, 0.0, ParkingPanel),
    };

    /// <summary>The street light a prefab is, if it is one.</summary>
    public static StreetLight? StreetLightOf(string prefabId)
    {
        foreach (var s in StreetLights) if (s.PrefabId == prefabId) return s;
        return null;
    }

    /// <summary>The tunnel fitting a prefab is, if it is one.</summary>
    public static TunnelLight? TunnelLightOf(string prefabId) => prefabId == Tunnel.PrefabId ? Tunnel : null;

    /// <summary>The installation a prefab is, if it is one.</summary>
    public static Installation? InstallationOf(string prefabId)
    {
        foreach (var i in Installations) if (i.PrefabId == prefabId) return i;
        return null;
    }

    /// <summary>Whether a prefab carries light.</summary>
    public static bool IsLamp(string prefabId) => StreetLightOf(prefabId) != null || TunnelLightOf(prefabId) != null || InstallationOf(prefabId) != null;

    /// <summary>
    /// The lamps an entity carries, added to <paramref name="into"/>. A street light is a pole whose centre is
    /// <paramref name="position"/> and whose own +Z faces the road, its fitting at the top and the overhang out;
    /// an installation is a box of <paramref name="size"/> filling its room, laid out by <see cref="Layout"/>.
    /// </summary>
    public static void Of(int id, string prefabId, Vector3 position, Quaternion rotation, Vector3 size, List<Lamp> into)
    {
        if (StreetLightOf(prefabId) is { } street)
        {
            var head = new Vector3(0f, size.Y / 2f, street.OverhangMetres);
            into.Add(new Lamp(id, position + Vector3.Transform(head, rotation), -Vector3.UnitY, street.Fitting, true));
            return;
        }
        if (TunnelLightOf(prefabId) is { } tunnel)
        {
            // The box touches the roof; the light leaves from its underside.
            into.Add(new Lamp(id, position + Vector3.Transform(new Vector3(0f, -size.Y / 2f, 0f), rotation), -Vector3.UnitY, tunnel.Fitting, false));
            return;
        }
        if (InstallationOf(prefabId) is not { } kind) return;
        foreach (var local in Layout(kind, size))
            into.Add(new Lamp(id, position + Vector3.Transform(local, rotation), -Vector3.UnitY, kind.Panel, false));
    }

    // A room's layout depends on its kind and size alone, and a building repeats both floor after floor.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string, Vector3), IReadOnlyList<Vector3>> Laid = new();

    /// <summary>
    /// Where a room's panels go, relative to the centre of a room of <paramref name="size"/>: the fewest on an even
    /// grid, as square in its cells as the room allows, whose direct light alone gives the working plane the kind's
    /// average and its minimum-to-average ratio. The plane is sampled every half metre, at most 48 a side, keeping
    /// 0.5 m from the walls as the standard does when the task's place is not known. The count grows by a twentieth at a
    /// time, so the answer is within that of the fewest; at each count the outer rows stand half a spacing from the
    /// walls, then a third, then a quarter, as designers bring them in to light the edges. Inter-reflections, which
    /// the picture does not draw, are the margin. If no grid of panels that do not touch meets the ratio, the one that
    /// came nearest while meeting the average is taken. Each point counts the panels within
    /// <see cref="ReachHeights"/> mounting heights of it: past that a panel's share is under a thousandth of the one
    /// overhead.
    /// </summary>
    public static IReadOnlyList<Vector3> Layout(Installation kind, Vector3 size)
        => Laid.GetOrAdd((kind.PrefabId, size), _ => LayOut(kind, size));

    /// <summary>How far a sample counts panels, in mounting heights above the plane.</summary>
    public const float ReachHeights = 6f;

    /// <summary>The outer rows' distance from the walls, in spacings, tried in turn.</summary>
    private static readonly float[] WallShares = { 0.5f, 1f / 3f, 0.25f };

    private static IReadOnlyList<Vector3> LayOut(Installation kind, Vector3 size)
    {
        float ceiling = size.Y / 2f - PanelDropMetres;
        float plane = -size.Y / 2f + (float)kind.WorkingPlaneMetres;
        if (!(size.X > 0f && size.Z > 0f) || ceiling <= plane) return Array.Empty<Vector3>();
        var samples = Samples(kind, size);
        float reach = ReachHeights * (ceiling - plane);

        // No fewer than the lumens could manage if every one of them landed on the plane.
        int n = Math.Max(1, (int)Math.Ceiling(kind.Lux * size.X * size.Z / kind.Panel.Lumens));
        (int Nx, int Nz, float Share, double Uniformity)? nearest = null;
        while (true)
        {
            int nx = Math.Clamp((int)MathF.Round(MathF.Sqrt(n * size.X / size.Z)), 1, n);
            int nz = (n + nx - 1) / nx;
            if ((nx > 1 && size.X / nx < PanelMetres) || (nz > 1 && size.Z / nz < PanelMetres)) break;
            foreach (float share in WallShares)
            {
                var (average, min) = Direct(kind, samples, size, ceiling, reach, nx, nz, share);
                if (average < kind.Lux) break;
                if (min >= kind.Uniformity * average) return Grid(size, ceiling, nx, nz, share);
                if (nearest is not { } best || min / average > best.Uniformity) nearest = (nx, nz, share, min / average);
            }
            n = nx * nz + Math.Max(1, nx * nz / 20);
        }
        return nearest is { } near ? Grid(size, ceiling, near.Nx, near.Nz, near.Share) : Array.Empty<Vector3>();
    }

    /// <summary>
    /// One row's spacing and its first panel's place from the near wall: <paramref name="count"/> panels along
    /// <paramref name="length"/>, the outer ones <paramref name="share"/> of a spacing from the walls.
    /// </summary>
    private static (float Spacing, float First) Row(float length, int count, float share)
    {
        float spacing = length / (count - 1 + 2 * share);
        return (spacing, share * spacing);
    }

    private static List<Vector3> Grid(Vector3 size, float ceiling, int nx, int nz, float share)
    {
        var (sx, fx) = Row(size.X, nx, share);
        var (sz, fz) = Row(size.Z, nz, share);
        var at = new List<Vector3>(nx * nz);
        for (int i = 0; i < nx; i++)
        for (int k = 0; k < nz; k++)
            at.Add(new Vector3(-size.X / 2 + fx + i * sx, ceiling, -size.Z / 2 + fz + k * sz));
        return at;
    }

    /// <summary>A grid's average and least direct illuminance over the samples, each counting the panels in reach.</summary>
    private static (double Average, double Min) Direct(Installation kind, Vector3[] samples, Vector3 size, float ceiling, float reach,
                                                       int nx, int nz, float share)
    {
        var (sx, fx) = Row(size.X, nx, share);
        var (sz, fz) = Row(size.Z, nz, share);
        float x0 = -size.X / 2 + fx, z0 = -size.Z / 2 + fz;
        double sum = 0.0, min = double.MaxValue;
        foreach (var s in samples)
        {
            int i0 = Math.Max(0, (int)MathF.Ceiling((s.X - reach - x0) / sx)), i1 = Math.Min(nx - 1, (int)MathF.Floor((s.X + reach - x0) / sx));
            int k0 = Math.Max(0, (int)MathF.Ceiling((s.Z - reach - z0) / sz)), k1 = Math.Min(nz - 1, (int)MathF.Floor((s.Z + reach - z0) / sz));
            double e = 0.0;
            for (int i = i0; i <= i1; i++)
            for (int k = k0; k <= k1; k++)
                e += new Lamp(0, new Vector3(x0 + i * sx, ceiling, z0 + k * sz), -Vector3.UnitY, kind.Panel, false)
                     .Illuminance(s, Vector3.UnitY);
            sum += e;
            min = Math.Min(min, e);
        }
        return (sum / samples.Length, min);
    }

    /// <summary>The points of a room's working plane the layout is judged on, relative to the room's centre.</summary>
    private static Vector3[] Samples(Installation kind, Vector3 size)
    {
        float hx = size.X / 2f, hz = size.Z / 2f;
        float plane = -size.Y / 2f + (float)kind.WorkingPlaneMetres;
        float inX = Math.Min(0.5f, size.X / 4f), inZ = Math.Min(0.5f, size.Z / 4f);
        int sx = Math.Clamp((int)MathF.Ceiling((size.X - 2 * inX) / 0.5f), 1, 48);
        int sz = Math.Clamp((int)MathF.Ceiling((size.Z - 2 * inZ) / 0.5f), 1, 48);
        var samples = new Vector3[sx * sz];
        for (int i = 0; i < sx; i++)
        for (int k = 0; k < sz; k++)
            samples[i * sz + k] = new Vector3(-hx + inX + (i + 0.5f) * (size.X - 2 * inX) / sx, plane,
                                              -hz + inZ + (k + 0.5f) * (size.Z - 2 * inZ) / sz);
        return samples;
    }

    /// <summary>The direct average and minimum-to-average on a room's working plane from a layout, as
    /// <see cref="Layout"/> measures it. For the tests and the report.</summary>
    public static (double Average, double Uniformity) Measure(Installation kind, Vector3 size, IReadOnlyList<Vector3> layout)
    {
        var samples = Samples(kind, size);
        double sum = 0.0, min = double.MaxValue;
        foreach (var point in samples)
        {
            double v = 0.0;
            foreach (var p in layout) v += new Lamp(0, p, -Vector3.UnitY, kind.Panel, false).Illuminance(point, Vector3.UnitY);
            sum += v;
            min = Math.Min(min, v);
        }
        double average = sum / samples.Length;
        return (average, average > 0 ? min / average : 0.0);
    }
}

/// <summary>
/// A street light's photocell (docs/GRAPHICS.md 7.1): on at 1.5 foot-candles falling, off at 1.5 times that rising,
/// the turn-on figure and the largest off-to-on ratio that utilities' specifications for ANSI C136.10 photocontrols
/// give, each cell calibrated within 0.3 foot-candles of the figure. The light it reads is the sun's and the sky's on
/// a level surface.
/// </summary>
public static class Photocell
{
    /// <summary>A foot-candle in lux.</summary>
    public const double FootCandle = 10.763910;

    /// <summary>The turn-on level, lux: 1.5 fc.</summary>
    public const double OnLux = 1.5 * FootCandle;

    /// <summary>The largest off-to-on ratio a photocontrol may have.</summary>
    public const double OffToOn = 1.5;

    /// <summary>How far one cell's calibration may stray from the figure, lux: 0.3 fc.</summary>
    public const double ToleranceLux = 0.3 * FootCandle;

    /// <summary>
    /// This cell's turn-on level, lux: the figure moved within the tolerance by the lamp's id, so a street's lamps come
    /// on over a few minutes, not on one frame.
    /// </summary>
    public static double OnLuxOf(int id)
    {
        uint h = (uint)id * 2654435761u;
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        double unit = (h & 0xFFFF) / 65535.0 * 2.0 - 1.0;
        return OnLux + unit * ToleranceLux;
    }

    /// <summary>
    /// Whether a cell has its lamp on in <paramref name="ambientLux"/>. Between its on and off levels it holds what it
    /// was, which is on through the morning's rise and off through the evening's fall; the world's clock says which,
    /// so no state is kept.
    /// </summary>
    public static bool IsOn(int id, double ambientLux, bool morning)
    {
        double on = OnLuxOf(id);
        if (ambientLux <= on) return true;
        if (ambientLux >= on * OffToOn) return false;
        return morning;
    }
}

/// <summary>
/// A colour temperature's linear sRGB colour with its luminance at 1: the Planckian locus's chromaticity by Kim, Kang and
/// Lee's cubic spline (valid from 1667 to 25 000 K), then XYZ to linear sRGB by IEC 61966-2-1's matrix.
/// </summary>
public static class ColourTemperature
{
    public static Vector3 Linear(double kelvin)
    {
        double t = Math.Clamp(kelvin, 1667.0, 25000.0);
        double t1 = 1e3 / t, t2 = t1 * t1, t3 = t2 * t1;
        double x = t <= 4000.0
            ? -0.2661239 * t3 - 0.2343589 * t2 + 0.8776956 * t1 + 0.179910
            : -3.0258469 * t3 + 2.1070379 * t2 + 0.2226347 * t1 + 0.240390;
        double y = t <= 2222.0 ? -1.1063814 * x * x * x - 1.34811020 * x * x + 2.18555832 * x - 0.20219683
                 : t <= 4000.0 ? -0.9549476 * x * x * x - 1.37418593 * x * x + 2.09137015 * x - 0.16748867
                 : 3.0817580 * x * x * x - 5.87338670 * x * x + 3.75112997 * x - 0.37001483;
        double bigX = x / y, bigZ = (1.0 - x - y) / y;
        double r = Math.Max(0.0, 3.2406 * bigX - 1.5372 - 0.4986 * bigZ);
        double g = Math.Max(0.0, -0.9689 * bigX + 1.8758 + 0.0415 * bigZ);
        double b = Math.Max(0.0, 0.0557 * bigX - 0.2040 + 1.0570 * bigZ);
        double luminance = 0.2126 * r + 0.7152 * g + 0.0722 * b;
        return new Vector3((float)(r / luminance), (float)(g / luminance), (float)(b / luminance));
    }
}
