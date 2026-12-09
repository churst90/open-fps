using System.Numerics;
using OpenFPS.Common;
using OpenFPS.Environment;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Models;
using OpenFPS.Physics;
using OpenFPS.Sound.Core.Nature;

namespace OpenFPS.Client.Core;

/// <summary>
/// The fires in a snapshot as the picture draws them (docs/GRAPHICS.md 7.3, stage 5 step 5): each body of fire the
/// sound burns (<see cref="FireSynth.CellGrid"/>) a flame as tall as its heat release makes it, leaning as far as the
/// wind at mid-flame tilts it (<see cref="FireSpread.Tilt"/>) and puffing at its body's rate
/// (<see cref="FireSynth.PuffHz"/>); the whole fire's glow as one light; and its smoke a plume rising at McCaffrey's
/// speed (<see cref="FireSpread.PlumeSpeed"/>), bent by the wind and as dark as the soot in it. Every fire is at the
/// point of its life the sound is (<see cref="FireSpec.LifeShare"/>), and water on it takes its share.
/// </summary>
public static class FireFlames
{
    /// <summary>The most fires drawn, the nearest first.</summary>
    public const int MaxFires = 32;

    /// <summary>The most flame quads drawn.</summary>
    public const int MaxFlames = 512;

    /// <summary>The quads a fire's smoke is drawn in.</summary>
    public const int SmokeRows = 16;

    /// <summary>The most smoke quads drawn.</summary>
    public const int MaxSmoke = MaxFires * SmokeRows;

    /// <summary>How far from the eye a fire is drawn, m.</summary>
    public const float RangeMetres = 3000f;

    /// <summary>The length of a plume drawn, in its fire's flame heights. ESTIMATE: past it the smoke has thinned to a
    /// haze the picture does not carry.</summary>
    public const float PlumeFlameHeights = 25f;

    /// <summary>A fire where it is: its entity, the middle of its bed and the floor under it, how it is turned, and
    /// what it is with when it was lit.</summary>
    public readonly record struct Placed(int Id, Vector3 At, float Floor, Quaternion Rotation, FireSpec Spec, double? LitAt);

    /// <summary>A fire's glow as one light: its entity, where it is and how bright.</summary>
    public readonly record struct Glow(int Id, Vector3 At, float Candela, float FalloffMetres);

    /// <summary>What the render thread draws for the fires: the quads' corners, four a quad, and the lights; and the
    /// illuminance the fires in sight give at the eye, lux, which the eye's exposure takes in as it does a lamp's.</summary>
    public sealed record Frame(FireCorner[] Flames, FireCorner[] Smoke, Glow[] Glows, double EyeLux);

    /// <summary>
    /// The soot a fuel gives per kilowatt released, g/s: its soot yield over its heat of combustion. Wood's 0.015 g/g
    /// over 12.4 kJ/g are ESTIMATES not checked against a table; a building's and a car's are ESTIMATES for timber and
    /// furnishings, and plastics and rubber.
    /// </summary>
    public static float SootPerKw(FireFuel fuel) => fuel switch
    {
        FireFuel.Structure => 0.03f / 15f,
        FireFuel.Vehicle => 0.08f / 25f,
        _ => 0.015f / 12.4f,
    };

    /// <summary>The share of the light on it the smoke scatters back. ESTIMATES: wood smoke pale grey, a building's
    /// darker, a car's nearly black.</summary>
    public static float SmokeAlbedo(FireFuel fuel) => fuel switch
    {
        FireFuel.Structure => 0.3f,
        FireFuel.Vehicle => 0.1f,
        _ => 0.6f,
    };

    /// <summary>
    /// The fires a snapshot's entities make, each with the floor under it: what changes only when the entities do.
    /// The key and spec are the sound's (<see cref="FireSpec.KeyForPlaced"/>), so a fire pit scaled up is a bigger
    /// fire in the picture too.
    /// </summary>
    public static List<Placed> Gather(WorldSnapshot snapshot)
    {
        var fires = new List<Placed>();
        foreach (var s in snapshot.Entities.Values)
        {
            if (s.Definition is not { } def) continue;
            string id = def.SoundEmitter.SoundId ?? "";
            if (!id.StartsWith("fire:", StringComparison.OrdinalIgnoreCase)) continue;
            FireSpec spec;
            double? litAt;
            try
            {
                string key = FireSpec.KeyForPlaced(id, def.Collider.Shape.IsRound(), def.Collider.Size, ModelLibrary.Presets.Fire);
                FireSpec.ParseKey(key, out _, out litAt);
                spec = ModelLibrary.Presets.Fire(key[5..]);
            }
            catch (Exception) { continue; }
            var at = s.Transform.Position;
            fires.Add(new Placed(s.Id, at, FloorUnder(snapshot.Geometry, s.Id, at), s.Transform.Rotation, spec, litAt));
        }
        return fires;
    }

    /// <summary>The floor under a fire's middle, its own box not counted; a metre under the middle if there is none.</summary>
    public static float FloorUnder(TriangleWorld? world, int owner, Vector3 at)
    {
        if (world == null) return at.Y - 1f;
        var filter = new ExceptOwners(owner);
        float floor = world.FloorAt(at.X, at.Z, at.Y, GeometryLayers.Ground, ref filter, out _);
        return floor > -999f ? floor : at.Y - 1f;
    }

    /// <summary>
    /// The share of its full heat release a fire burns at now, on the shared clock's <paramref name="worldSeconds"/>:
    /// its life, less what water has taken; none once it is out.
    /// </summary>
    public static float Share(in Placed fire, double worldSeconds, bool running, float quench)
    {
        if (!running) return 0f;
        double age = fire.LitAt is double lit ? worldSeconds - lit : double.NaN;
        return FireSpec.LifeShare(fire.Spec, age) * (1f - Math.Clamp(quench, 0f, 1f));
    }

    /// <summary>
    /// The quads and lights for <paramref name="fires"/> as they burn at <paramref name="worldSeconds"/> in
    /// <paramref name="wind"/>, the nearest <see cref="MaxFires"/> to <paramref name="eye"/>. Each fire's running and
    /// its water are read from <paramref name="snapshot"/>'s entities when it has one.
    /// </summary>
    public static Frame Build(IReadOnlyList<Placed> fires, WorldSnapshot? snapshot, Vector3 eye, double worldSeconds, WindAir wind)
    {
        var flames = new List<FireCorner>();
        var smoke = new List<FireCorner>();
        var glows = new List<Glow>();
        var near = new List<(float D2, int I)>();
        float r2 = RangeMetres * RangeMetres;
        for (int i = 0; i < fires.Count; i++)
        {
            float d2 = Vector3.DistanceSquared(fires[i].At, eye);
            if (d2 <= r2) near.Add((d2, i));
        }
        near.Sort((a, b) => a.D2.CompareTo(b.D2));
        foreach (var (_, i) in near.Take(MaxFires))
        {
            var fire = fires[i];
            bool running = true;
            float quench = 0f;
            if (snapshot != null && snapshot.Entities.TryGetValue(fire.Id, out var s) && s.Definition is { } def)
            {
                running = def.SoundEmitter.SynthRunning;
                quench = def.SoundEmitter.Quench;
            }
            float share = Share(fire, worldSeconds, running, quench);
            if (share <= 0f) continue;
            if (Burn(fire, share, wind, flames, smoke) is { } glow) glows.Add(glow);
        }
        return new Frame(flames.ToArray(), smoke.ToArray(), glows.ToArray(), EyeLux(glows, snapshot?.Geometry, eye));
    }

    /// <summary>
    /// The illuminance at <paramref name="eye"/> from the glows it can see, lux: each glow's candela over the square of
    /// its distance, no nearer than a metre. A glow behind a wall gives none.
    /// </summary>
    public static double EyeLux(IReadOnlyList<Glow> glows, TriangleWorld? world, Vector3 eye)
    {
        double lux = 0.0;
        foreach (var glow in glows)
        {
            Vector3 to = glow.At - eye;
            float d = to.Length();
            if (d > glow.FalloffMetres) continue;
            var filter = new ExceptOwners(glow.Id);
            if (world != null && d > 0.1f
                && world.Any(eye, to / d, d - 0.1f, GeometryLayers.Physical, RayFaces.Both, ref filter)) continue;
            lux += glow.Candela / Math.Max(1.0, d * d);
        }
        return lux;
    }

    /// <summary>One fire's flames and smoke added to the quads' corners, and its glow; null if there is no room for its
    /// flames (<see cref="MaxFlames"/>).</summary>
    public static Glow? Burn(in Placed fire, float share, WindAir wind, List<FireCorner> flames, List<FireCorner> smoke)
    {
        var spec = fire.Spec;
        float heat = spec.HeatReleaseKw * share;
        // As the server's spread grows a flame with its life (FireSpread), Q^(2/5).
        float flame = spec.FlameHeightMetres * MathF.Pow(MathF.Max(0.01f, share), 0.4f);
        var (nx, nz, d) = FireSynth.CellGrid(spec);
        float w = spec.AreaWidth, dep = spec.AreaDepth;
        var cells = new List<Vector2>(nx * nz);
        for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                float x = -0.5f * w + w * (ix + 0.5f) / nx, z = -0.5f * dep + dep * (iz + 0.5f) / nz;
                if (spec.Outline.Contains(x, z)) cells.Add(new Vector2(x, z));
            }
        if (cells.Count == 0) cells.Add(Vector2.Zero);
        if (flames.Count / 4 + cells.Count > MaxFlames) return null;

        // The flames stand in the fuel bed, half its height up. ESTIMATE: they rise from among the burning fuel.
        float foot = fire.Floor + 0.5f * spec.FuelHeightMetres;
        var downwind = new Vector3(wind.Downwind.X, 0f, wind.Downwind.Z);
        float cellHeat = heat / cells.Count;
        float tilt = FireSpread.Tilt(cellHeat, d, WindField.MeanAt(wind.Speed, MathF.Max(0.5f, 0.5f * flame)));
        var axis = Vector3.Normalize(new Vector3(0f, MathF.Cos(tilt), 0f) + MathF.Sin(tilt) * downwind);
        float puffs = FireSynth.PuffHz(d);

        // The radiated share of the heat leaves through the flames' surface: each body a cylinder as wide as it and as
        // tall as the flame, with its top.
        double lumens = FireLight.Lumens(FireSpread.RadiantFraction * heat);
        double surface = cells.Count * (Math.PI * d * flame + Math.PI * d * d / 4.0);
        float luminance = (float)FireLight.Luminance(lumens, surface);
        // The flame's edge averages 0.8 of the quad's half-width at its foot (flame.mat), so the quad is the body's
        // width over 0.8; its tip reaches 1.4 times the mean height at the top of a puff.
        float half = 0.5f * d / 0.8f, top = 1.5f * flame;
        for (int c = 0; c < cells.Count; c++)
        {
            var off = Vector3.Transform(new Vector3(cells[c].X, 0f, cells[c].Y), fire.Rotation);
            var at = new Vector3(fire.At.X + off.X, foot, fire.At.Z + off.Z);
            float phase = Phase(fire.Id, c);
            Quad(flames, at, at + axis * top, axis, axis, half, half, 0f, top, luminance, luminance, phase,
                 puffs, puffs, flame, flame, 0f);
        }

        // The smoke leaves the flames' tip and rises at the plume's speed, carried by the wind at its height; it
        // widens as it goes and the soot in it spreads through the wider section. Its quads reach twice its 1/e
        // half-width, where the Gaussian profile the shader gives it has fallen to 2 per cent.
        float soot = SootPerKw(spec.Fuel) * heat;
        float albedo = SmokeAlbedo(spec.Fuel);
        float width = spec.Outline.EquivalentDiameter;
        float length = PlumeFlameHeights * MathF.Max(0.5f, flame);
        float firePhase = Phase(fire.Id, -1);
        var point = new Vector3(fire.At.X, foot, fire.At.Z) + axis * flame;
        float risen = flame, path = 0f;
        Row(out var rowAxis, out float rowSpeed, out float rowHalf, out float rowDepth);
        for (int k = 0; k < SmokeRows && smoke.Count / 4 < MaxSmoke; k++)
        {
            float step = length / SmokeRows;
            var next = point + rowAxis * step;
            float nextPath = path + step;
            risen = MathF.Max(risen, next.Y - foot);
            var (a0, s0, h0, t0) = (rowAxis, rowSpeed, rowHalf, rowDepth);
            path = nextPath;
            Row(out rowAxis, out rowSpeed, out rowHalf, out rowDepth);
            // The first row fades in from the flames' tip, where the smoke leaves the flames, and the last rows fade
            // to nothing, so the plume has no edge where it starts or stops being drawn.
            float fade0 = k == 0 ? 0f : Math.Clamp((SmokeRows - k) / 4f, 0f, 1f);
            float fade1 = Math.Clamp((SmokeRows - k - 1) / 4f, 0f, 1f);
            Quad(smoke, point, next, a0, rowAxis, 2f * h0, 2f * rowHalf, path - step, path, t0 * fade0, rowDepth * fade1,
                 firePhase, s0, rowSpeed, 2f * h0, 2f * rowHalf, albedo);
            point = next;
        }
        var glowAt = new Vector3(fire.At.X, foot, fire.At.Z) + axis * (0.5f * flame);
        float candela = (float)FireLight.Candela(lumens);
        return new Glow(fire.Id, glowAt, candela, (float)FireLight.FalloffMetres(candela));

        void Row(out Vector3 along, out float speed, out float halfWidth, out float depth)
        {
            float rise = FireSpread.PlumeSpeed(heat, risen);
            float carry = WindField.MeanAt(wind.Speed, MathF.Max(0.5f, risen));
            var v = new Vector3(0f, rise, 0f) + carry * downwind;
            speed = v.Length();
            along = v / MathF.Max(1e-4f, speed);
            halfWidth = 0.5f * width + (float)FireLight.PlumeSpread * (flame + path);
            depth = (float)FireLight.SmokeDepth(soot, speed, halfWidth);
        }
    }

    // Adds one quad's four corners: the two at its foot, then the two at its head.
    private static void Quad(List<FireCorner> into, Vector3 from, Vector3 to, Vector3 axisFrom, Vector3 axisTo,
                             float halfFrom, float halfTo, float upFrom, float upTo, float valueFrom, float valueTo,
                             float phase, float rateFrom, float rateTo, float lengthFrom, float lengthTo, float albedo)
    {
        var foot = new FireCorner(from, -1f, halfFrom, upFrom, valueFrom, axisFrom, phase, rateFrom, lengthFrom, albedo);
        var head = new FireCorner(to, -1f, halfTo, upTo, valueTo, axisTo, phase, rateTo, lengthTo, albedo);
        into.Add(foot);
        into.Add(foot with { Side = 1f });
        into.Add(head);
        into.Add(head with { Side = 1f });
    }

    // A phase of a body's own, 0..1, the same on every client.
    private static float Phase(int id, int body)
    {
        uint h = unchecked((uint)id * 2654435761u ^ (uint)(body + 7) * 40503u);
        h ^= h >> 15;
        h *= 2246822519u;
        h ^= h >> 13;
        return (h & 0xFFFF) / 65536f;
    }
}
