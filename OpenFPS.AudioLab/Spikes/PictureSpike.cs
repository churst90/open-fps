using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Common.Networking;
using OpenFPS.Graphics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Server.Core;
using OpenFPS.Server.Repositories;
using OpenFPS.Server.Systems;

namespace OpenFPS.AudioLab.Spikes;

/// <summary>
/// --picture [map=city] at=E,N,H [heading=DEG[,DEG...]] [pitch=DEG] [size=WxH] [hour=H] [day=D] [full] [opengl]
/// [flat] [scale=S] [frames=N] [wind=SPEED,FROM] [rain=MM_PER_HOUR] [falling=KIND] [still] [sweep=N] [walk=N] [walkstep=M] [hold=N] [resky] [unlanded]
/// [shot=DIR] [run=N] [glow=X,Z,HEIGHT] [lamps] [park=PRESET[:BODY[:MAKE]]@E,N,H,HEADING[;...]] [siren] [signal=left|right] [unshadowed] [probe=E,N[,E,N...]] out=FILE.png
///
/// The camera instrument (docs/GRAPHICS.md section 6): what a player standing at a /tp spot sees, drawn off screen
/// the way the client draws it, to a PNG. at= is in player coordinates (east, north, height of the feet), heading
/// 0 north and 90 east, pitch above the level positive. hour= is the world's local solar time (default noon) and
/// day= the day of the year (default the equinox), the picture's moment as the sound's is. The world is what a
/// streamed client holds standing there, or every definition with full, with the map's composites placed (parked cars
/// among them) and what moves within the client's range drawn where it stands. Several headings make a picture each, the
/// heading added to the file's name. The sky's light on each surface is scaled by how much of the sky it sees (SkyMap),
/// the exposure is the eye's where it stands and looks (Photometer.Sight), and the lamps the
/// client would draw from there are lit. Surfaces are drawn with their texture sets from the cache or
/// OPENFPS_TEXTURES (stage 4), waited for before the picture is taken; flat draws every surface in its card's colour.
/// scale= draws at that share of the pixels each way and scales up, as /graphics scale does (default 1).
/// frames=N draws the settled view N more times and prints the mean time a frame, read-back included, and the time a
/// new sky and its reflections add to a frame, as the client's quarter-second sky does. wind= is the
/// ten-metre wind that ripples the water, m/s and the bearing it blows from (default the client's before the server
/// speaks: 4.5 from 250). rain= draws the world after hours of rain at that rate (stage 5): the roads' water settled
/// at it, the wet map built around the eye as the client builds it, and the time that took; and what falls at that
/// rate (step 3), rain unless falling= names freezing, sleet, snow or a hailstone's size (hail=25mm and the like), drawn
/// a few seconds into its fall; still draws the wet world with nothing falling, to set beside it. Rain or dry, the map
/// carries the dirt the roads and the walks lay (step 6), as the client's does, and the spike prints its time.
/// lux=E,N,H,NE,NN[,NH] prints what each lamp puts on a surface there facing that way, drawn or not, and the sums. sweep=N turns the eye a degree a frame for N frames from each heading, saving every frame beside the picture. unlanded draws the lamps to their
/// fittings' whole reach, as before their cones were landed. walk=N steps the eye walkstep= metres (default 2) a
/// frame along the heading for N frames, choosing and swapping the lamps as the client does, every frame saved.
/// hold=N draws the view three frames without waiting and reads the fourth, N times, each read saved; resky sets the sky
/// cube again before each fourth frame, as the client did four times a second until 12-09.
/// run=N draws N frames one after another as the game's render loop does, none waited for, each read back when the GPU has
/// drawn it and saved, with the rain falling and, with glow=x,z,height, a fire's light there changing every frame. lamps
/// lists the lamps drawn from the eye: where each hangs, where its axis lands and the light of its pool. park= parks
/// each preset named (or PRESET:BODY, to draw one of the preset's bodies, and PRESET:BODY:MAKE to draw that body as a
/// chosen make) at its spot and heading, as a copy of the first vehicle the map has with the preset changed, so a car
/// on no map can be seen (a measured body, stage 6);
/// siren turns their sirens on, so a patrol car's bar flashes;
/// signal= puts their indicators on, caught lit. Cars' lamps are lit when the client would light them (at night, or
/// while rain or snow falls), and the nearest cars' beams and bars are drawn as the client draws them, the nearest
/// beams shadowed; unshadowed draws every beam without, to set a frame's time beside.
/// time=N draws the settled view N frames one after another as the game's render loop does, none read back, and prints the
/// median and 95th percentile of the time between frames, of the CPU's part of a frame (textures, beginFrame, render,
/// endFrame) and of the GPU's own time as Filament times it: what limits the frame rate. scale= is the client's render scale,
/// fastgpu draws OpenGL on the fast card as the game does. cascades=N sets the sun's shadow cascades, nolampshadow takes the street lamps' shadows off, unshadowed the car beams'. nightcolour=off draws without the eye's low-light night adaptation. noglare and noao turn the bloom and the ambient occlusion off, to see what each costs. aureole=off draws the sky without the sun's aureole, aureole=REACH[,RADIUS[,PEAKSCALE]] with the law changed (degrees, degrees, a factor), and cube=N with a sky cube of N texels a face: to tell what a ring or an edge round the sun is made of.
/// Needs libopenfps_filament where the loader finds it: LD_LIBRARY_PATH=lib.
/// </summary>
public static class PictureSpike
{
    private static string? Arg(string[] args, string name) => args.FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..];
    private static float Num(string[] args, string name, float fallback)
        => Arg(args, name) is { } s ? float.Parse(s, CultureInfo.InvariantCulture) : fallback;

    public static int Run(string[] args)
    {
        AcousticRegistry.Initialize();
        Serilog.Log.Logger = new Serilog.LoggerConfiguration().MinimumLevel.Warning().CreateLogger();
        string mapId = Arg(args, "map") ?? "city";
        string output = Arg(args, "out") ?? "picture.png";
        if (!WalkPairSpike.Load(mapId, out var maps)) return 1;
        // The composites the map records (buildings put together from parts, the parked cars), as the server
        // places them at startup.
        new CompositeService(maps, new PrefabRepository(OpenFPS.AudioLab.LabPaths.Server("prefabs")),
            new CompositeRepository(Path.Combine(Path.GetTempPath(), "openfps-no-composites-" + Guid.NewGuid()))).PlaceRecorded(maps);
        maps.TryGetMap(mapId, out var ecs, out _, out _, out var lookup);
        maps.TryGetMapData(mapId, out var data);

        var feet = Arg(args, "at") is { } atArg ? Parse(atArg) : maps.GetSpawnPoint(mapId).Position;
        var eye = feet + new Vector3(0f, LocalPlayerState.StandingEyeHeight, 0f);
        float pitchDeg = Num(args, "pitch", 0f);
        var headings = (Arg(args, "heading") ?? "0").Split(',').Select(h => float.Parse(h, CultureInfo.InvariantCulture)).ToArray();
        var size = (Arg(args, "size") ?? "1280x720").Split('x').Select(uint.Parse).ToArray();
        float hour = Num(args, "hour", 12f);
        float scale = Num(args, "scale", 1f);
        int frames = (int)Num(args, "frames", 0f);
        int sweep = (int)Num(args, "sweep", 0f);
        int walk = (int)Num(args, "walk", 0f);
        float walkStep = Num(args, "walkstep", 2f);
        var wind = WindWeather.Default.At(0);
        if (Arg(args, "wind") is { } windArg)
        {
            var w = windArg.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            wind = WindAir.FromCompass(w[0], w.Length > 1 ? w[1] : WindWeather.PrevailingFromDegrees, 0f);
        }
        int day = (int)Num(args, "day", OpenFPS.Environment.AirLayers.EquinoxDay);
        var sky = ClientGraphicsSystem.LightAt(hour, day);
        float? rain = Arg(args, "rain") is { } rainArg ? float.Parse(rainArg, CultureInfo.InvariantCulture) : null;
        var falling = rain is { } fallRate ? Falling(Arg(args, "falling"), fallRate) : OpenFPS.Environment.Precipitation.None;

        List<EntityDefinition> defs;
        if (!args.Contains("full") && data.TileMetres > 0 && maps.TryGetTiles(mapId, out var tiles))
        {
            var interest = new TileInterest { Radii = StreamRadii.Default };
            defs = new List<EntityDefinition>();
            foreach (int id in TileStreamer.Begin(interest, tiles, feet))
                if (lookup.TryGetValue(id, out var e) || tiles.TryGetGlobal(id, out e)) defs.Add(TileStreamer.Definition(ecs, e, tiles, interest));
        }
        else defs = EntityDefinitionFactory.StaticDefinitions(ecs);
        // What moves (a parked car, a walker) is drawn once a state has placed it: its definition, and a state at
        // rest where the map puts it, as far off as the client draws bodies.
        var moving = new List<Arch.Core.Entity>();
        ecs.Query(new Arch.Core.QueryDescription().WithAll<OpenFPS.Common.Components.Transform, OpenFPS.Common.Components.Velocity>(),
                  (Arch.Core.Entity e, ref OpenFPS.Common.Components.Transform t) =>
                  {
                      if (!ecs.Has<OpenFPS.Common.Components.PlayerComponent>(e)
                          && Vector3.Distance(t.Position, feet) < ClientGraphicsSystem.BodyRangeMetres) moving.Add(e);
                  });
        var states = new List<EntityState>(moving.Count);
        foreach (var e in moving)
        {
            var def = EntityDefinitionFactory.From(ecs, e);
            defs.Add(def);
            states.Add(new EntityState { EntityId = def.EntityId, Transform = QuantizedTransform.FromTransform(def.Transform) });
        }
        int signal = Arg(args, "signal") switch { "left" => -1, "right" => 1, _ => 0 };
        var forcedBodies = new Dictionary<int, string>();
        var forcedMakes = new Dictionary<int, string>();
        if (Arg(args, "park") is { } parkArg) Park(ecs, parkArg, defs, states, args.Contains("siren"), signal, forcedBodies, forcedMakes);
        var clock = Stopwatch.StartNew();
        var (_, snap) = GeometryParitySpike.ClientSnapshots(defs, data.TileMetres, states);
        Console.WriteLine($"  {defs.Count:N0} definitions; triangle world {(snap.Geometry?.TriangleCount ?? 0):N0} triangles "
                        + $"in {snap.Geometry?.Instances.Length ?? 0} pieces, built in {clock.ElapsedMilliseconds} ms");

        var carLights = new List<CarLights.Light>();
        var lamps = ClientGraphicsSystem.LampsOf(snap);
        var drawing = new ClientGraphicsSystem(new LocalPlayerState())
        {
            LampsOn = ClientGraphicsSystem.LampsWanted(sky, falling),
            ForcedBodies = forcedBodies,
            ForcedMakes = forcedMakes,
        };
        drawing.UseLamps(lamps);
        drawing.FittingLight(ClientGraphicsSystem.AmbientLux(sky), hour < 12f);
        if (Arg(args, "meter") is { } meterArg)
        {
            // meter=E,N,HEADING[,PITCH];...: what the client's exposure is made from at each spot, as numbers and no picture
            // (engine x east, z north; the eye is the standing height above the floor at 0.1).
            foreach (var spot in meterArg.Split(';'))
            {
                var q = spot.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                var at = PlayerCoordinates.ToWorld(q[0], q[1], 0.1f) + new Vector3(0f, LocalPlayerState.StandingEyeHeight, 0f);
                float hd = q[2] * MathF.PI / 180f, pt = (q.Length > 3 ? q[3] : 0f) * MathF.PI / 180f;
                var fwd = new Vector3(MathF.Sin(hd) * MathF.Cos(pt), MathF.Sin(pt), MathF.Cos(hd) * MathF.Cos(pt));
                var chosen = lamps.Choose(at, ClientGraphicsSystem.AmbientLux(sky), hour < 12f, snap.Geometry, true);
                var cube = ClearSky.Make(sky.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands);
                var sight = SkyView.SightOf(snap.Geometry, at, sky, fwd, cube.HorizontalLux) with { PoolLux = chosen.PoolLux };
                double evEye = Photometer.TargetEv100(ExposureMode.Eye, sky, cube.HorizontalLux, chosen.EyeLux, sight);
                double evGentle = Photometer.TargetEv100(ExposureMode.Gentle, sky, cube.HorizontalLux, chosen.EyeLux, sight);
                Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"  meter {q[0]:F1},{q[1]:F1} heading {q[2]:F0}: {chosen.Lamps.Count} lamps, lamp lux at the eye {chosen.EyeLux:G3}, pools in sight {chosen.PoolLux:G3} lux, sight sky {sight.Sky:F2} ahead {sight.Ahead:F2} "
                    + $"gain {sight.AheadGain:F2} open {sight.OpenShare:F2}; EV100 eye {evEye:F2}, gentle {evGentle:F2}"));
            }
            return 0;
        }
        var bodies = drawing.BodiesOf(snap, -1, eye, 0.0, carLights);
        // An imported body is made on another thread and drawn as its stand-in until it is: wait for them, as the pictures do.
        var madeBy = Stopwatch.StartNew();
        while (bodies.Any(b => b.Ready == null) && madeBy.Elapsed.TotalSeconds < 60)
        {
            Thread.Sleep(20);
            bodies = drawing.BodiesOf(snap, -1, eye, 0.0, carLights);
        }
        if (args.Contains("unshadowed"))
            for (int i = 0; i < carLights.Count; i++) carLights[i] = carLights[i] with { Shadows = false };
        Console.WriteLine($"  {carLights.Count} car lights, {carLights.Count(l => l.Shadows)} shadowed");
        var lit = lamps.Choose(eye, ClientGraphicsSystem.AmbientLux(sky), hour < 12f, snap.Geometry);
        Console.WriteLine($"  {lamps.All.Count:N0} lamps in the world; {lit.Lamps.Count} drawn from here, "
                        + $"{lit.EyeLux:F1} lux on the eye from those in sight");
        var on = lamps.On(ClientGraphicsSystem.AmbientLux(sky), hour < 12f);
        var glowAt = ClearSky.GlowOf(on, eye);
        Vector3 glow = glowAt.Zenith, low = glowAt.Toward(Vector3.Normalize(new Vector3(0f, 0.035f, -1f)));
        Console.WriteLine($"  {on.Count(l => l.Photocell):N0} street lamps lit, "
                        + $"{on.Where(l => l.Photocell).Sum(l => l.Fitting.Lumens) / 1e6:F2} Mlm; the town's glow overhead "
                        + $"{0.2126f * glow.X + 0.7152f * glow.Y + 0.0722f * glow.Z:G3} cd/m2, "
                        + $"{0.2126f * low.X + 0.7152f * low.Y + 0.0722f * low.Z:G3} two degrees up to the north");
        if (args.Contains("lamps"))
            foreach (var l in lit.Lamps)
                Console.WriteLine($"    lamp {l.Id} at {l.At.X:F1},{l.At.Y:F1},{l.At.Z:F1} axis {l.Axis.X:F2},{l.Axis.Y:F2},{l.Axis.Z:F2} "
                                + $"lands {l.AxisMetres:F1} m, reach {l.FalloffMetres:F1} m, {l.Fitting.Lumens:F0} lm, pool {l.PoolFacing(eye):F2} lux");
        if (Arg(args, "lux") is { } luxArg)
        {
            // lux=E,N,H,NE,NN,NH: what each lamp in the world puts on a surface at that spot (player coordinates) facing that way,
            // those drawn from here and those left out, and the sum of each. A bus's side is lux=x,y,1.5,1,0,0.
            var q = luxArg.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            var point = PlayerCoordinates.ToWorld(q[0], q[1], q[2]);
            var facing = Vector3.Normalize(PlayerCoordinates.ToWorld(q[3], q[4], q.Length > 5 ? q[5] : 0f));
            var drawnPositions = new HashSet<Vector3>(lit.Lamps.Select(l => l.At));
            double drawnSum = 0, leftSum = 0;
            foreach (var l in lamps.On(ClientGraphicsSystem.AmbientLux(sky), hour < 12f))
            {
                double e = l.Illuminance(point, facing);
                if (e <= 0.0) continue;
                bool drawn = drawnPositions.Contains(l.At);
                if (drawn) drawnSum += e; else leftSum += e;
                if (e > 0.05) Console.WriteLine($"    lux {e:F2} from lamp {l.Id} at {l.At.X:F1},{l.At.Y:F1},{l.At.Z:F1} axis {l.Axis.X:F2},{l.Axis.Y:F2},{l.Axis.Z:F2} {l.Fitting.Lumens:F0} lm {l.Fitting.Candela:F0} cd reach {l.FalloffMetres:F0} m, {(drawn ? "drawn" : "NOT drawn")}");
            }
            Console.WriteLine($"  lux at {q[0]:F1},{q[1]:F1},{q[2]:F1} facing {q[3]:F0},{q[4]:F0}: drawn {drawnSum:F2}, left out {leftSum:F2}; {lit.Lamps.Count} drawn");
        }
        var soiling = ClientGraphicsSystem.SoilingOf(MapRoadsBuilder.Build(data, Array.Empty<CrossingRails>()));
        ClientGraphicsSystem.Wet? wet = null;
        Wetness.Globals wetGlobals = Wetness.Globals.Dry;
        if (rain is not { })
        {
            clock.Restart();
            var map = WetMap.Build(snap.Geometry, eye, soiling: soiling);
            double buildMs = clock.Elapsed.TotalMilliseconds;
            wet = new ClientGraphicsSystem.Wet(map, map.Halves());
            wetGlobals = Wetness.Of(0f, 0f, Vector2.Zero, map);
            int sheltered = map.Sheltered.Count(v => v > 0f), worn = map.Exposed.Count(v => v < 0f);
            Console.WriteLine($"  dry: map {map.Size}x{map.Size} of {map.CellMetres} m built in {buildMs:F0} ms; "
                            + $"{sheltered:N0} covered cells out of doors, {worn:N0} cells of worn grass");
        }
        if (rain is { } rate)
        {
            var water = new OpenFPS.Environment.RoadWater();
            water.Settle(rate, 0f);
            var puddles = maps.TryGetRoads(mapId, out var net) ? new OpenFPS.Environment.PuddleField(net.Roads.Select(r => r.ToCarriageway()).ToList()) : null;
            clock.Restart();
            var map = WetMap.Build(snap.Geometry, eye, (p, material) => ClientGraphicsSystem.StandingMm(puddles, water, p, material), soiling);
            double buildMs = clock.Elapsed.TotalMilliseconds;
            wet = new ClientGraphicsSystem.Wet(map, map.Halves());
            wetGlobals = Wetness.Of(ClientGraphicsSystem.TextureFill(water), wind.Speed, new Vector2(wind.East, wind.North), map, rate,
                                      ClientGraphicsSystem.RingsIn(rate));
            int covered = 0, standing = 0;
            for (int i = 0; i < map.Top.Length; i++)
            {
                if (map.WaterMm[i] > 0f) standing++;
                if (map.Top[i] > WetMap.NoSurface && map.Top[i] > 2.5f) covered++;
            }
            Console.WriteLine($"  rain {rate:F1} mm/h: wet map {map.Size}x{map.Size} of {map.CellMetres} m built in {buildMs:F0} ms "
                            + $"({clock.Elapsed.TotalMilliseconds - buildMs:F0} ms to halves); {standing:N0} cells with water standing, "
                            + $"{covered:N0} topped above the eye; {puddles?.PuddlesOn(0).Count ?? 0} puddles on the first road");
        }
        var fall = args.Contains("still") ? RainFall.None : RainFall.Build(falling, RainFall.FocalPixels((int)size[1]));
        if (falling.Falling && fall.Count > 0)
        {
            var sizes = RainFall.SizesOf(falling, RainFall.FocalPixels((int)size[1]));
            Console.WriteLine($"  {falling.Kind} {falling.RateMmPerHour:F1} mm/h: {fall.Count:N0} particles drawn of "
                            + $"{RainFall.CountAtFullReach(sizes):N0} in sight, boxes at {fall.Shrink:F2} of their reach, "
                            + $"the largest {sizes.Max(s => s.Side) * fall.Shrink:F1} m a side");
        }
        {
            // The sky map, timed as the client's niced thread builds it (the picture builds its own in Build).
            var built = System.Diagnostics.Stopwatch.StartNew();
            var skyMap = SkyMap.Build(snap.Geometry, eye, lamps: lamps.On(ClientGraphicsSystem.AmbientLux(sky), hour < 12f));
            int cell = Math.Clamp((int)MathF.Floor((eye.X - skyMap.Origin.X) / skyMap.CellMetres), 0, skyMap.Size - 1)
                       + skyMap.Size * Math.Clamp((int)MathF.Floor((eye.Z - skyMap.Origin.Y) / skyMap.CellMetres), 0, skyMap.Size - 1);
            if (Arg(args, "probe") is { } probeArg)
            {
                // probe=E1,N1,E2,N2...: the light thrown up and sent back down at those spots, without and with what the openings let in.
                var p = probeArg.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                var withDay = SkyMap.Build(snap.Geometry, eye, lamps: lamps.On(ClientGraphicsSystem.AmbientLux(sky), hour < 12f));
                var cube = ClearSky.Make(sky.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands);
                CoveredDaylight.Add(withDay, snap.Geometry, eye, ClientGraphicsSystem.DaylightOf(sky, cube.HorizontalLux, cube.HorizontalColour));
                for (int k = 0; k + 1 < p.Length; k += 2)
                {
                    int c = Math.Clamp((int)MathF.Floor((p[k] - skyMap.Origin.X) / skyMap.CellMetres), 0, skyMap.Size - 1);
                    int r = Math.Clamp((int)MathF.Floor((p[k + 1] - skyMap.Origin.Y) / skyMap.CellMetres), 0, skyMap.Size - 1);
                    int i = r * skyMap.Size + c;
                    Console.WriteLine($"  probe {p[k]:F1},{p[k + 1]:F1}: sky share {skyMap.Covered[i]:F2}; up {skyMap.Bounce[i]:F1} -> {withDay.Bounce[i]:F1} lux, "
                                    + $"down {skyMap.Returned[i]:F1} -> {withDay.Returned[i]:F1} lux");
                }
            }
            Console.WriteLine($"  sky map {skyMap.Size}x{skyMap.Size} of {skyMap.CellMetres} m built in {built.Elapsed.TotalMilliseconds:F0} ms; "
                            + $"here {skyMap.At(eye, covered: false):F2} on top, {skyMap.At(eye, covered: true):F2} under cover, "
                            + $"its floor throwing up {skyMap.Bounce[cell]:F0} lux and its cover {skyMap.Returned[cell]:F0} back down; "
                            + $"eye sees {SkyView.Factor(snap.Geometry, eye):F2} of the sky");
        }
        // fastgpu asks OpenGL for the fast card from inside the process, as the game does.
        if (args.Contains("nolampshadow")) ClientGraphicsSystem.LampShadows = false;
        if (args.Contains("fastgpu")) OpenFPS.Graphics.Scene.FastGpu = true;
        if (Arg(args, "nightcolour")?.ToLowerInvariant() == "off") NightColour.Enabled = false;
        int backend = args.Contains("opengl") ? OpenFPS.Native.Filament.Filament.BackendOpenGL : OpenFPS.Native.Filament.Filament.BackendVulkan;
        foreach (float headingDeg in headings)
        {
            float heading = headingDeg * MathF.PI / 180f, pitch = pitchDeg * MathF.PI / 180f;
            var pose = new ClientGraphicsSystem.Pose(eye, new Vector3(MathF.Sin(heading) * MathF.Cos(pitch), MathF.Sin(pitch),
                                                                       MathF.Cos(heading) * MathF.Cos(pitch)));
            // Each picture is a scene of its own: Picture makes one and lets it go.
            double frameMs = 0, skyMs = 0;
            var picture = new WorldPicture { Runner = work => work(), Textures = args.Contains("flat") ? null : new SurfaceTextures() };
            clock.Restart();
            bool windowed = Arg(args, "window") != null;
            Action<Scene> build = scene =>
            {
                var rainWind = RainFall.WindAtHeight(wind, eye.Y - feet.Y);
                scene.RenderScale(scale);
                float ev = ClientGraphicsSystem.Build(scene, sky, snap.Geometry, eye, walk > 0 ? null : lamps, hour,
                                                      land: !args.Contains("unlanded"), forward: pose.Forward, dry: false,
                                                      mode: Arg(args, "exposure") switch { "steady" => ExposureMode.Steady, "gentle" => ExposureMode.Gentle, _ => ExposureMode.Eye });
                if (Arg(args, "ev") is { } evArg) { ev = float.Parse(evArg, CultureInfo.InvariantCulture); scene.ExposureEv100(ev); }
                Console.WriteLine($"  heading {headingDeg:F0}: exposure EV100 {ev:F2}");
                picture.Update(scene, snap.Geometry, bodies, budgetMs: double.MaxValue);
                ClientGraphicsSystem.DrawCarLights(scene, carLights, new Dictionary<long, int>());
                picture.Settle(scene);
                ClientGraphicsSystem.Ripple(scene, picture, wind);
                if (wet != null) scene.WetCells(wet.Halves, wet.Map.Size);
                scene.Wet(wetGlobals);
                ClientGraphicsSystem.Look(scene, pose);
                if (fall.Count > 0)
                {
                    if (scene.Rain(fall.Starts, fall.Drops, fall.Count, fall.Brightness, fall.Refracts, out string why))
                        ClientGraphicsSystem.Move(scene, FallSeconds, ev, new Vector3(rainWind.East, 0f, rainWind.North) * FallSeconds, rainWind);
                    else Console.WriteLine($"  the rain was refused: {why}");
                }
                // sweep=N turns the eye a degree a frame for N frames, each saved, to catch what changes between frames.
                for (int i = 1; i <= sweep; i++)
                {
                    float turned = heading + i * MathF.PI / 180f;
                    ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(eye, new Vector3(MathF.Sin(turned) * MathF.Cos(pitch),
                        MathF.Sin(pitch), MathF.Cos(turned) * MathF.Cos(pitch))));
                    if (scene.Read(out _) is { } turnedFrame)
                        Png.Save(Path.ChangeExtension(output, null) + $"-h{headingDeg:F0}-t{i:D3}.png", turnedFrame, (int)size[0], (int)size[1]);
                }
                if (sweep > 0) ClientGraphicsSystem.Look(scene, pose);
                // walk=N steps the eye forward walkstep= metres a frame for N frames, choosing and swapping the lamps
                // as the client does (one record of the spots across frames), each frame saved.
                if (walk > 0)
                {
                    var spots = new Dictionary<(int, Vector3, float, bool), int>();
                    var flat = Vector3.Normalize(new Vector3(pose.Forward.X, 0f, pose.Forward.Z));
                    for (int i = 0; i <= walk; i++)
                    {
                        var at = eye + flat * (i * walkStep);
                        var chosen = lamps.Choose(at, ClientGraphicsSystem.AmbientLux(sky), hour < 12f, snap.Geometry, !args.Contains("unlanded"));
                        ClientGraphicsSystem.Light(scene, chosen.Lamps, spots, chosen.Faint);
                        ClientGraphicsSystem.RainLights(scene, chosen.Lamps, sky, at);
                        ClientGraphicsSystem.Look(scene, new ClientGraphicsSystem.Pose(at, pose.Forward));
                        if (scene.Read(out _) is { } walked)
                            Png.Save(Path.ChangeExtension(output, null) + $"-h{headingDeg:F0}-w{i:D3}.png", walked, (int)size[0], (int)size[1]);
                    }
                }
                // hold=N: the same view drawn as the client draws it, frames one after another without waiting, every
                // fourth read back and saved, to catch what changes when nothing moves.
                int hold = (int)Num(args, "hold", 0f);
                var heldSky = args.Contains("resky") ? ClearSky.Make(sky.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands) : null;
                for (int i = 0; i < hold; i++)
                {
                    for (int k = 0; k < 3; k++)
                    {
                        if (heldSky != null && k == 2) scene.SkyCube(heldSky.Size, heldSky.Faces, heldSky.RadianceSh, aureole: heldSky.Aureole);
                        scene.Render();
                    }
                    if (scene.Read(out _) is { } held)
                        Png.Save(Path.ChangeExtension(output, null) + $"-h{headingDeg:F0}-f{i:D3}.png", held, (int)size[0], (int)size[1]);
                }
                // run=N: the game's loop, frames drawn without waiting and read back as they come.
                int run = (int)Num(args, "run", 0f);
                if (run > 0)
                {
                    var glowAt = Arg(args, "glow") is { } g ? Parse(g) : (Vector3?)null;
                    var flicker = new Random(7);
                    int glowId = 0;
                    var taken = new byte[]?[run];
                    var runClock = Stopwatch.StartNew();
                    for (int k = 0, tries = 0; k < run && tries < 20 * run; tries++)
                    {
                        if (glowAt is { } at)
                            glowId = scene.Point(glowId, at + new Vector3(0f, 0.3f * flicker.NextSingle(), 0f),
                                                 2000f + 1500f * flicker.NextSingle(), 40f + 8f * flicker.NextSingle(),
                                                 new Vector3(1f, 0.55f, 0.25f));
                        if (fall.Count > 0)
                            ClientGraphicsSystem.Move(scene, FallSeconds + runClock.Elapsed.TotalSeconds, ev,
                                                      new Vector3(rainWind.East, 0f, rainWind.North) * FallSeconds, rainWind);
                        if (scene.RenderCapture(1000 + k)) k++;
                        else Thread.Sleep(2);
                        for (int j = 0; j < k; j++)
                            if (taken[j] == null && scene.TakeCapture(1000 + j, out _, out _) is { } got) taken[j] = got;
                    }
                    while (taken.Any(t => t == null) && runClock.Elapsed.TotalSeconds < 600)
                    {
                        if (!scene.Render()) Thread.Sleep(2);
                        for (int j = 0; j < run; j++)
                            if (taken[j] == null && scene.TakeCapture(1000 + j, out _, out _) is { } got) taken[j] = got;
                    }
                    for (int j = 0; j < run; j++)
                        if (taken[j] is { } frame)
                            Png.Save(Path.ChangeExtension(output, null) + $"-h{headingDeg:F0}-r{j:D3}.png", frame, (int)size[0], (int)size[1]);
                    Console.WriteLine($"  run: {taken.Count(t => t != null)} of {run} frames in {runClock.ElapsedMilliseconds} ms");
                }
                // aureole=off|DEG: the sky drawn again without the sun's aureole, or with its reach cut at that many degrees, to tell what
                // each of the sun's rings and edges is made of.
                // cube=N: the sky cube at N texels a face instead of 64.
                string? aureoleArg;
                if (Arg(args, "aureole") != null || Arg(args, "cube") != null)
                {
                    aureoleArg = Arg(args, "aureole") ?? "";
                    var again = ClearSky.Make(sky.SunTo, Arg(args, "cube") is { } cubeArg ? int.Parse(cubeArg) : ClearSky.CubeSize, ClientGraphicsSystem.Bands);
                    var law = again.Aureole;
                    if (aureoleArg == "off") law = null;
                    else if (law != null && aureoleArg != "")
                    {
                        // REACH[,RADIUS[,PEAKSCALE]] in degrees and a factor.
                        var parts = aureoleArg.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
                        law[7] = parts[0] * MathF.PI / 180f;
                        if (parts.Length > 1) law[6] = parts[1] * MathF.PI / 180f;
                        if (parts.Length > 2) for (int c = 3; c < 6; c++) law[c] *= parts[2];
                    }
                    scene.SkyCube(again.Size, again.Faces, again.RadianceSh, aureole: law);
                }
                if (args.Contains("noglare")) scene.Glare(false);
                if (args.Contains("nolocal")) scene.LocalAdaptation(false);
                if (args.Contains("noao")) scene.AmbientOcclusion(false);
                if (Arg(args, "cascades") is { } cascadeArg) scene.SunShadows(cascades: uint.Parse(cascadeArg));
                if (Arg(args, "scale") is { } scaleArg) scene.RenderScale(float.Parse(scaleArg, CultureInfo.InvariantCulture));
                int timed = (int)Num(args, "time", 0f);
                if (timed > 0 && !windowed) TimeFrames(scene, timed);
                // frames=N draws the settled view N more times and reports the mean, read-back included.
                if (frames > 0)
                {
                    scene.Read(out _);
                    var frameClock = Stopwatch.StartNew();
                    for (int i = 0; i < frames; i++) scene.Read(out _);
                    frameMs = frameClock.Elapsed.TotalMilliseconds / frames;
                    var cube = ClearSky.Make(sky.SunTo, ClearSky.CubeSize, ClientGraphicsSystem.Bands);
                    frameClock.Restart();
                    for (int i = 0; i < frames; i++) { scene.SkyCube(cube.Size, cube.Faces, cube.RadianceSh, aureole: cube.Aureole); scene.Read(out _); }
                    skyMs = frameClock.Elapsed.TotalMilliseconds / frames - frameMs;
                }
            };
            string error = "";
            if (windowed)
            {
                // window=SECONDS draws the view for that long into a real X window at the full size, as the game does: a
                // swap chain on a window, presented, readable unless noreadable. Prints where the render thread's time went.
                // live=SPEED has the client's own graphics system follow an eye walking along the heading at SPEED m/s, on a
                // loop like the game's, instead of the one still view: lamps chosen, sky and wet maps remade on the niced
                // threads, the picture following each new snapshot.
                Action<Renderer>? live = null;
                if (Arg(args, "live") is { } liveArg)
                {
                    float speed = float.Parse(liveArg, CultureInfo.InvariantCulture);
                    var flat = new Vector3(MathF.Sin(heading), 0f, MathF.Cos(heading));
                    drawing.SetRoads(MapRoadsBuilder.Build(data, Array.Empty<CrossingRails>()));
                    live = renderer =>
                    {
                        drawing.Attach(renderer);
                        // The client's clock starts at noon: without the world's time the live view was always day.
                        drawing.SetWorldTime(hour, day, 1000.0);
                        var lived = Stopwatch.StartNew();
                        int lastReport = -1;
                        bool jumped = false;
                        drawing.SetWorldTime(hour, day, 1000.0);
                        while (!liveStop)
                        {
                            double t = lived.Elapsed.TotalSeconds;
                            drawing.Update(new ClientGraphicsSystem.Pose(eye + flat * (float)(speed * t), pose.Forward), snap, -1,
                                           t + 1000.0, wind, args.Contains("nofire") ? double.NaN : t + 5000.0);
                            // OPENFPS_LAB_HOURJUMP=SECONDS,HOUR: the world's clock jumps (a server's /time, or an evening run on).
                            if (System.Environment.GetEnvironmentVariable("OPENFPS_LAB_HOURJUMP") is { Length: > 0 } jump && jump.Split(',') is [var at, var to]
                                && t >= double.Parse(at, CultureInfo.InvariantCulture) && !jumped)
                            { jumped = true; drawing.SetWorldTime(float.Parse(to, CultureInfo.InvariantCulture), day, t + 1000.0); }
                            if ((int)t != lastReport) { lastReport = (int)t; Console.WriteLine($"  t={t:F0}s {drawing.ExposureReport()}"); Console.WriteLine($"    hook parts, ms a frame: {drawing.TakeHookParts()}"); }
                            Thread.Sleep(8);
                        }
                        drawing.Detach();
                    };
                }
                WindowRun(build, size[0], size[1], backend, (int)Num(args, "window", 10f), !args.Contains("noreadable"), (int)Num(args, "cap", 60), live, Arg(args, "shot"));
                continue;
            }
            var rgba = Renderer.Picture(size[0], size[1], build, out error, backend);
            if (rgba == null) { Console.WriteLine($"  no picture: {error}"); return 1; }
            string file = headings.Length == 1 ? output : Path.ChangeExtension(output, null) + $"-h{headingDeg:F0}.png";
            Png.Save(file, rgba, (int)size[0], (int)size[1]);
            Console.WriteLine($"  eye {PlayerCoordinates.Format(eye)} heading {headingDeg:F0} pitch {pitchDeg:F0} "
                            + $"hour {hour:F2} day {day}: {picture.PiecesDrawn} pieces and {bodies.Count} bodies "
                            + $"with {picture.SetsDrawn} texture sets in {clock.ElapsedMilliseconds} ms, {file}");
            if (frames > 0) Console.WriteLine($"  {frameMs:F2} ms a frame over {frames} frames; a new sky adds {skyMs:F2} ms");
            foreach (string failed in picture.TextureFailures) Console.WriteLine($"  texture set failed: {failed}");
        }
        return 0;
    }

    // The game's render thread on a real window of the screen's: an override-redirect child of the root, so no window manager
    // moves or focuses it (the compositor still draws it). Intervals are every gap between drawn frames.
    private static volatile bool liveStop;

    private static void WindowRun(Action<Scene> build, uint width, uint height, int backend, int seconds, bool readable, int cap, Action<Renderer>? live, string? shot)
    {
        IntPtr display = XOpenDisplay(IntPtr.Zero);
        int screen = XDefaultScreen(display);
        ulong root = XRootWindow(display, screen);
        ulong top = XCreateSimpleWindow(display, root, 0, 0, width, height, 0, 0, 0);
        var attributes = new byte[128];
        BitConverter.GetBytes(1).CopyTo(attributes, 88);
        XChangeWindowAttributes(display, top, 1UL << 9, attributes);
        XMapWindow(display, top);
        // As the game's: the picture is a child window of a toplevel that something else (GTK there) owns.
        ulong win = System.Environment.GetEnvironmentVariable("OPENFPS_LAB_TOPLEVEL") == "1" ? top : XCreateSimpleWindow(display, top, 0, 0, width, height, 0, 0, 0);
        if (win != top) XMapWindow(display, win);
        XFlush(display);
        var renderer = new Renderer { FrameCap = cap, Intervals = new List<float>() };
        if (live == null) renderer.Post(build);
        if (!renderer.Start(win, width, height, backend, readable)) { Console.WriteLine($"  window: {renderer.Failure}"); return; }
        liveStop = false;
        var liveThread = live == null ? null : new Thread(() => live(renderer)) { IsBackground = true, Name = "Live" };
        liveThread?.Start();
        Thread.Sleep(live == null ? 3000 : 8000);
        // OPENFPS_LAB_RESTART=1: what /graphics off then on does: the same graphics system on a new renderer, so a new scene.
        if (live != null && System.Environment.GetEnvironmentVariable("OPENFPS_LAB_RESTART") == "1")
        {
            if (System.Environment.GetEnvironmentVariable("OPENFPS_LAB_FRAMES") is { Length: > 0 } before)
            {
                using var first = new ManualResetEventSlim();
                renderer.Capture(1, Path.Combine(before, "before"), _ => first.Set());
                first.Wait(20000);
            }
            liveStop = true;
            liveThread!.Join();
            renderer.Dispose();
            renderer = new Renderer { FrameCap = cap, Intervals = new List<float>() };
            if (!renderer.Start(win, width, height, backend, readable)) { Console.WriteLine($"  window: {renderer.Failure}"); return; }
            liveStop = false;
            var again = renderer;
            liveThread = new Thread(() => live(again)) { IsBackground = true, Name = "Live" };
            liveThread.Start();
            Thread.Sleep(8000);
        }
        if (System.Environment.GetEnvironmentVariable("OPENFPS_LAB_FRAMES") is { Length: > 0 } frameDir)
        {
            using var saved = new ManualResetEventSlim();
            renderer.Capture(3, frameDir, _ => saved.Set());
            saved.Wait(20000);
        }
        renderer.TakeStats();
        int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
        long f0 = Interlocked.Read(ref renderer.Frames);
        renderer.Intervals = new List<float>();
        var census = new OpenFPS.Native.Platform.ThreadCensus();
        census.Since(8);
        var clock = Stopwatch.StartNew();
        Thread.Sleep(seconds * 1000);
        if (live != null && System.Environment.GetEnvironmentVariable("OPENFPS_LAB_FRAMES") is { Length: > 0 } lateDir)
        {
            using var late = new ManualResetEventSlim();
            renderer.Capture(1, Path.Combine(lateDir, "late"), _ => late.Set());
            late.Wait(20000);
        }
        var s = renderer.TakeStats();
        var iv = renderer.Intervals.OrderBy(x => x).ToList();
        double secs = clock.Elapsed.TotalSeconds;
        long frames = Interlocked.Read(ref renderer.Frames) - f0;
        double n = Math.Max(1, s.Frames);
        string Q(double q) => iv.Count == 0 ? "n/a" : $"{iv[Math.Min(iv.Count - 1, (int)(iv.Count * q))]:F1}";
        Console.WriteLine($"  window {width}x{height} {renderer.Backend} readable={readable} cap={cap}: {frames / secs:F1} frames a second; interval ms median {Q(0.5)} p90 {Q(0.9)} p99 {Q(0.99)} max {Q(1.0)}; "
                        + $"{s.Slow} over 50 ms");
        Console.WriteLine($"    a frame, mean ms: commands {s.Commands / n:F2} hook {s.Every / n:F2} textures {s.Pump / n:F2} begin {s.Begin / n:F2} render {s.Render / n:F2} end {s.End / n:F2} sleep {s.Sleep / n:F2}; "
                        + $"worst begin {s.MaxBegin:F0} render {s.MaxRender:F0} end {s.MaxEnd:F0} work {s.MaxWork:F0}; refused {s.Refused}; GPU {s.Gpu / Math.Max(1, s.GpuFrames):F1} mean; GC {GC.CollectionCount(0) - g0}/{GC.CollectionCount(1) - g1}/{GC.CollectionCount(2) - g2}");
        Console.WriteLine($"    threads, in cores: {census.Since(8, "Render", "FEngine::loop", "JobSystem::loop")}");
        Console.WriteLine("    first intervals: " + string.Join(' ', renderer.Intervals.Take(40).Select(x => x.ToString("F0"))));
        if (shot != null)
        {
            // shot=DIR saves one frame as the window shows it, to see what the measured frames drew.
            using var saved = new ManualResetEventSlim();
            renderer.Capture(1, shot, said => { Console.WriteLine("    " + said); saved.Set(); });
            saved.Wait(10000);
        }
        liveStop = true;
        liveThread?.Join();
        renderer.Dispose();
        XDestroyWindow(display, top);
        XCloseDisplay(display);
    }

    /// <summary>A real X window as <see cref="WindowRun"/> makes it, for the busy street's window mode (docs/GRAPHICS.md stage 9).</summary>
    internal static (IntPtr Display, ulong Top, ulong Win) OpenWindow(uint width, uint height)
    {
        IntPtr display = XOpenDisplay(IntPtr.Zero);
        int screen = XDefaultScreen(display);
        ulong root = XRootWindow(display, screen);
        ulong top = XCreateSimpleWindow(display, root, 0, 0, width, height, 0, 0, 0);
        var attributes = new byte[128];
        BitConverter.GetBytes(1).CopyTo(attributes, 88);
        XChangeWindowAttributes(display, top, 1UL << 9, attributes);
        XMapWindow(display, top);
        ulong win = XCreateSimpleWindow(display, top, 0, 0, width, height, 0, 0, 0);
        XMapWindow(display, win);
        XFlush(display);
        return (display, top, win);
    }

    internal static void CloseWindow(IntPtr display, ulong top)
    {
        XDestroyWindow(display, top);
        XCloseDisplay(display);
    }

    private const string X11 = "libX11.so.6";
    [System.Runtime.InteropServices.DllImport(X11)] private static extern IntPtr XOpenDisplay(IntPtr name);
    [System.Runtime.InteropServices.DllImport(X11)] private static extern int XCloseDisplay(IntPtr display);
    [System.Runtime.InteropServices.DllImport(X11)] private static extern int XDefaultScreen(IntPtr display);
    [System.Runtime.InteropServices.DllImport(X11)] private static extern ulong XRootWindow(IntPtr display, int screen);
    [System.Runtime.InteropServices.DllImport(X11)]
    private static extern ulong XCreateSimpleWindow(IntPtr display, ulong parent, int x, int y, uint width, uint height, uint borderWidth, ulong border, ulong background);
    [System.Runtime.InteropServices.DllImport(X11)] private static extern int XChangeWindowAttributes(IntPtr display, ulong window, ulong mask, byte[] attributes);
    [System.Runtime.InteropServices.DllImport(X11)] private static extern int XMapWindow(IntPtr display, ulong window);
    [System.Runtime.InteropServices.DllImport(X11)] private static extern int XDestroyWindow(IntPtr display, ulong window);
    [System.Runtime.InteropServices.DllImport(X11)] private static extern int XFlush(IntPtr display);

    // The game's loop with nothing read back: the time between frames, the CPU's part and the GPU's, median and 95th percentile.
    private static void TimeFrames(Scene scene, int count)
    {
        // As the game's loop does: a frame Filament skips to keep pace is tried again after two milliseconds.
        for (int i = 0; i < 40; ) if (scene.Render()) i++; else Thread.Sleep(2);
        scene.Read(out _);
        var wall = new List<double>(); var call = new List<double>(); var gpu = new List<double>();
        var pump = new List<double>(); var begin = new List<double>(); var render = new List<double>(); var end = new List<double>();
        var total = Stopwatch.StartNew();
        double last = total.Elapsed.TotalMilliseconds;
        for (int i = 0; i < count; )
        {
            double before = total.Elapsed.TotalMilliseconds;
            if (!scene.Render()) { Thread.Sleep(2); continue; }
            i++;
            double now = total.Elapsed.TotalMilliseconds;
            call.Add(now - before); wall.Add(now - last); last = now;
            if (scene.FrameTiming() is { } t)
            {
                pump.Add(t.Pump); begin.Add(t.Begin); render.Add(t.Render); end.Add(t.End);
                if (t.Gpu > 0) gpu.Add(t.Gpu);
            }
        }
        scene.Read(out _);
        double all = total.Elapsed.TotalMilliseconds;
        static string P(List<double> v)
        {
            if (v.Count == 0) return "n/a";
            var s = v.OrderBy(x => x).ToList();
            return $"{s[s.Count / 2]:F2}/{s[(int)(s.Count * 0.95)]:F2}";
        }
        Console.WriteLine($"  timed {count} frames in {all:F0} ms: {all / count:F2} ms a frame ({1000.0 * count / all:F1} per second); "
                        + $"median/p95 ms: between frames {P(wall)}, Render call {P(call)} (pump {P(pump)}, begin {P(begin)}, "
                        + $"render {P(render)}, end {P(end)}), GPU {P(gpu)}");
    }

    // How long the picture's rain has been falling, s: any time will do, as each particle starts anywhere in its box.
    private const float FallSeconds = 3f;

    // What falls at a rate: rain, freezing rain, sleet, snow, or hail of a stone's size ("hail=25mm").
    private static OpenFPS.Environment.Precipitation Falling(string? kind, float rate)
    {
        if (kind != null && kind.StartsWith("hail=") && OpenFPS.Environment.Hydrometeors.TryParseHail(kind[5..], out float mm))
            return new(OpenFPS.Environment.PrecipitationKind.Hail, rate, 0f, mm);
        return new(kind switch
        {
            "freezing" => OpenFPS.Environment.PrecipitationKind.FreezingRain,
            "sleet" => OpenFPS.Environment.PrecipitationKind.Sleet,
            "snow" => OpenFPS.Environment.PrecipitationKind.Snow,
            _ => OpenFPS.Environment.PrecipitationKind.Rain,
        }, rate);
    }

    // Each preset of park= at its spot: the map's first vehicle with the preset changed, under a new id.
    private static void Park(Arch.Core.World ecs, string parkArg, List<EntityDefinition> defs, List<EntityState> states,
                             bool siren, int signal, Dictionary<int, string> forcedBodies, Dictionary<int, string> forcedMakes)
    {
        Arch.Core.Entity? some = null;
        string? was = null;
        ecs.Query(new Arch.Core.QueryDescription().WithAll<OpenFPS.Common.Components.SoundEmitterComponent, OpenFPS.Common.Components.Velocity>(),
                  (Arch.Core.Entity e, ref OpenFPS.Common.Components.SoundEmitterComponent emitter) =>
                  {
                      if (some == null && OpenFPS.Models.ModelKindTable.KnownVehiclePreset(emitter.SoundId) is { } preset)
                      { some = e; was = preset; }
                  });
        if (some is not { } vehicle || was == null) { Console.Error.WriteLine("  park=: the map has no vehicle to copy"); return; }
        int id = defs.Count == 0 ? 1 : defs.Max(d => d.EntityId);
        foreach (string one in parkArg.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var (named, spot) = (one[..one.IndexOf('@')], one[(one.IndexOf('@') + 1)..].Split(','));
            string[] nameParts = named.Split(':');
            string preset = nameParts[0];
            string? body = nameParts.Length > 1 && nameParts[1].Length > 0 ? nameParts[1] : null;
            string? make = nameParts.Length > 2 && nameParts[2].Length > 0 ? nameParts[2] : null;
            if (body != null && !MeasuredBody.BodiesOf(preset).Contains(body))
            {
                // An outline on no preset list (the minivan) can still be drawn on a preset's fit for the picture only.
                if (!MeasuredBody.Bodies.ContainsKey(body))
                {
                    Console.Error.WriteLine($"  park=: {preset} has no body {body}");
                    continue;
                }
                Console.WriteLine($"  park=: drawing {body} on {preset}'s fit for the picture only (not listed on it)");
            }
            if (make != null)
            {
                if (!MeasuredBody.Makes.TryGetValue(make, out var chosen) || body == null
                    || !MeasuredBody.Bodies.TryGetValue(body, out var outline)
                    || !chosen.Builds(outline.Class) || !chosen.Sells(outline.Year))
                {
                    Console.Error.WriteLine($"  park=: {preset} {body} is not built as {make}");
                    continue;
                }
            }
            var def = EntityDefinitionFactory.From(ecs, vehicle);
            def.EntityId = ++id;
            var emitter = def.SoundEmitter;
            emitter.SoundId = emitter.SoundId[..^was.Length] + preset;
            def.SoundEmitter = emitter;
            if (body != null) forcedBodies[def.EntityId] = body;
            if (make != null) forcedMakes[def.EntityId] = make;
            var f = spot.Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            var transform = def.Transform;
            transform.Position = PlayerCoordinates.ToWorld(f[0], f[1], f[2]);
            // Heading 0 north, 90 east, as the camera's: the body's forward is +z.
            transform.Rotation = Quaternion.CreateFromAxisAngle(Vector3.UnitY, f[3] * MathF.PI / 180f);
            def.Transform = transform;
            defs.Add(def);
            states.Add(new EntityState { EntityId = def.EntityId, Transform = QuantizedTransform.FromTransform(def.Transform),
                                         Signals = (ushort)((siren ? OpenFPS.Sound.VehicleSignalBits.Encode(false, false, true, OpenFPS.Sound.SirenMode.Wail) : 0)
                                                            | OpenFPS.Sound.VehicleSignalBits.Indicator(signal)) });
            Console.WriteLine($"  parked {named} (copied from a {was}) at {one[(one.IndexOf('@') + 1)..]}");
        }
    }

    private static Vector3 Parse(string s)
    {
        var f = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
        return PlayerCoordinates.ToWorld(f[0], f[1], f[2]);
    }
}
