using System.Numerics;

namespace OpenFPS.Graphics;

/// <summary>
/// A vehicle's lamps, light bar and doors as the picture draws them (docs/GRAPHICS.md 7.4, stage 6 steps 4 to 7): the
/// faces that glow, the lights they throw, the bar's flashing and a door's swing. Pure, so it runs on the game loop.
/// </summary>
public static class CarLights
{
    /// <summary>
    /// A dipped beam's intensity, cd: UN ECE R112's floor at 50R and 75R for a class B passing beam, 12 lx on a screen
    /// 25 m off, which is 12 x 25² cd. Its zone I ceiling is twice that, so the whole beam at this figure passes it.
    /// </summary>
    public const float HeadCandela = 12f * 25f * 25f;

    /// <summary>A rear position lamp, cd: UN ECE R7 asks 4 to 17 on its axis; the middle of that.</summary>
    public const float TailCandela = 10f;

    /// <summary>A stop lamp, cd: UN ECE R7 asks 60 to 185 on its axis; the middle of that.</summary>
    public const float StopCandela = 120f;

    /// <summary>A reversing lamp, cd. UN ECE R23 was not read: 80 is the floor as remembered, an ESTIMATE.</summary>
    public const float ReverseCandela = 80f;

    /// <summary>
    /// A direction indicator, cd, front and rear: UN ECE R6 asks at least 175 of a front one and 50 to 350 of a rear
    /// one, as remembered (R6 was not read), an ESTIMATE. A front one is given about twice its floor, a rear one the
    /// middle of its range.
    /// </summary>
    public const float FrontIndicatorCandela = 400f, RearIndicatorCandela = 200f;

    /// <summary>
    /// How long an indicator's flash cycle is, s: SAE J590 asks 60 to 120 flashes a minute, and 90, the middle, is the
    /// relay the driver hears (DrivingAids). Lit for the first half, from the moment it is switched on.
    /// </summary>
    public const double IndicatorCycleSeconds = 60.0 / 90.0;

    /// <summary>
    /// A light bar's flash, cd: at least 600 at its peak, which SAE J595 asks of a yellow warning beacon (as the CDC's
    /// NIOSH report on warning lights quotes it). Red and blue are given the same, an ESTIMATE.
    /// </summary>
    public const float BarCandela = 600f;

    /// <summary>
    /// Flashes a second for each colour of a light bar: SAE J595 asks 1 to 2 (1990, as the NIOSH report quotes it);
    /// SAE J845 allows 1 to 4. The middle of J595's. UN ECE R65's figure was not read.
    /// </summary>
    public const float FlashesPerSecond = 1.5f;

    /// <summary>
    /// Where a dipped beam's cut-off is, radians below the horizontal: UN ECE R112 aims its horizontal part 1% down
    /// (25 cm on a screen 25 m off).
    /// </summary>
    public static readonly float CutOffRadians = MathF.Atan(0.01f);

    /// <summary>
    /// How far below the cut-off a dipped beam reaches its full intensity, radians: R112's points 50L, 50V and 50R lie
    /// 0.86° down, where the beam must be at its 50R figure.
    /// </summary>
    public static readonly float FullBelowCutOffRadians = 0.86f * MathF.PI / 180f - CutOffRadians;

    /// <summary>A dipped beam's half-width, radians: about what one spreads across the road. An ESTIMATE: R112's
    /// zone IV runs 12° to either side.</summary>
    public static readonly float BeamHalfAngle = 12f * MathF.PI / 180f;

    /// <summary>How far a dipped beam is drawn, m: R112's farthest point, 75R, is 75 m out.</summary>
    public const float BeamReachMetres = 75f;

    /// <summary>How far a light bar's flash is drawn, m.</summary>
    public const float BarReachMetres = 30f;

    /// <summary>A dipped beam's lamp: a warm white, a halogen bulb's 3200 K (an ESTIMATE; LED lamps run cooler).</summary>
    public static readonly Vector3 HeadColour = ColourTemperature.Linear(3200.0);

    /// <summary>Signal red and blue: sRGB's red and blue primaries, the reddest and bluest the picture can show, each
    /// its luminance 1.</summary>
    public static readonly Vector3 Red = new(1f / 0.2126f, 0f, 0f);
    public static readonly Vector3 Blue = new(0f, 0f, 1f / 0.0722f);

    /// <summary>Signal amber, its luminance 1: sRGB (255, 126, 0), the SAE and ECE amber as Wikipedia gives it, whose
    /// green is 0.2086 linear.</summary>
    public static readonly Vector3 Amber = new Vector3(1f, 0.2086f, 0f) / (0.2126f + 0.7152f * 0.2086f);

    // Lenses unlit: a clear one over a reflector, a red one and a blue one (linear). ESTIMATES.
    private static readonly Vector3 ClearLens = new(0.6f, 0.6f, 0.6f);
    private static readonly Vector3 RedLens = new(0.35f, 0.01f, 0.01f);
    private static readonly Vector3 BlueLens = new(0.01f, 0.02f, 0.3f);
    private static readonly Vector3 AmberLens = new(0.45f, 0.12f, 0.01f);
    private const float LensRoughness = 0.15f;

    /// <summary>What a vehicle is doing with its lamps.</summary>
    /// <param name="Lamps">Its head and rear position lamps are on.</param>
    /// <param name="Braking">Its stop lamps are on.</param>
    /// <param name="Reversing">Its reversing lamps are on.</param>
    /// <param name="Flash">Its light bar's red half (+1) or blue half (-1) is lit, or neither (0); null for no bar.</param>
    /// <param name="Indicator">Which indicator is switched on: -1 left, +1 right, 0 neither.</param>
    /// <param name="IndicatorLit">Whether it is in the lit half of its flash.</param>
    public readonly record struct State(bool Lamps, bool Braking, bool Reversing, int? Flash, int Indicator = 0,
                                        bool IndicatorLit = false);

    /// <summary>Whether an indicator switched on <paramref name="seconds"/> ago is lit now.</summary>
    public static bool IndicatorLit(double seconds) => seconds >= 0.0 && seconds % IndicatorCycleSeconds < IndicatorCycleSeconds / 2.0;

    /// <summary>
    /// The light bar's flash at <paramref name="seconds"/>: red for the first half of each cycle and blue for the
    /// second, each colour <see cref="FlashesPerSecond"/> times a second, from a phase that is the vehicle's own so a
    /// street of them does not flash together. +1 red, -1 blue.
    /// </summary>
    public static int Flash(double seconds, int id)
    {
        double phase = (id * 0.6180339887) % 1.0;
        double cycle = (seconds * FlashesPerSecond + phase) % 1.0;
        if (cycle < 0.0) cycle += 1.0;
        return cycle < 0.5 ? 1 : -1;
    }

    /// <summary>
    /// A passenger saloon's ceiling lights, lit with the lamps: two LED strips, one along each side of the ceiling.
    /// The design is the illuminance a transit coach's seats are specified to: the Georgia DOAS transit bus
    /// specification (Cat 1 coach, seating area lighting) asks 15 fc (161 lx) at each seat on a plane 45 degrees
    /// from horizontal, 10 fc (108 lx) on the aisle floor and 7 fc on the rear bench; the design takes 130 lx averaged
    /// over the floor with a utilisation of 0.45 (a long, narrow cavity of mid-grey liner), and the strips shine it as
    /// a Lambertian surface: luminance = flux / (pi * area).
    /// </summary>
    public const float SaloonLux = 130f, SaloonUtilisation = 0.45f;

    /// <summary>Set only by AudioLab to leave out the bus saloon's panels (without=saloon); false in the game.</summary>
    public static bool LabNoSaloon { get; set; }

    /// <summary>A saloon's geometry, m: the strips' width and thickness and how far they stand inboard of the side
    /// liner; the roof's thickness above the liner; the liner's distance inside the glass. ESTIMATES.</summary>
    public const float StripWidth = 0.12f, StripThickness = 0.02f, StripOffset = 0.14f, CeilingThickness = 0.08f, LinerInset = 0.08f;

    /// <summary>A saloon's seats, poles and cab, m: seat heads stand this far above the windows' sill; seat rows' pitch,
    /// width, thickness, inset from the liner, and the clear space at each end; poles' pitch; a rail's drop below the
    /// ceiling, its across and thickness; the cab's depth behind the front face (to the bulkhead) and the driver's
    /// seat's distance in front of it. ESTIMATES; they give the windows something to show.</summary>
    public const float SeatHeadAbove = 0.55f, SeatPitch = 0.85f, SeatWidth = 0.45f, SeatThickness = 0.12f, SeatInset = 0.3f,
                       SeatsFromBack = 0.5f, SeatsFromFront = 1.0f, PolePitch = 2.4f, RailDrop = 0.55f, RailAcross = 0.55f,
                       RailThickness = 0.04f, CabDepth = 1.8f, CabSeatFromBulkhead = 0.6f;

    /// <summary>Seat fabric and pole albedo: dark upholstery (0.12) and black-coated steel (0.05).</summary>
    private static readonly Vector3 SeatColour = new(0.12f, 0.12f, 0.12f), RailColour = new(0.05f, 0.05f, 0.05f);

    /// <summary>How much of the upper liner's light the lower band keeps: the strips are overhead, so the wall is
    /// dimmer toward the sill. An ESTIMATE.</summary>
    public const float LinerLowFraction = 0.35f;

    /// <summary>The liner's albedo: a mid-grey panel, as a transit saloon's wall liner is.</summary>
    public const float LinerAlbedo = 0.3f;
    private static readonly Vector3 LinerColour = new(LinerAlbedo, LinerAlbedo, LinerAlbedo);

    /// <summary>The ceiling strips' colour: a 4000 K neutral white, as saloon LEDs are.</summary>
    public static readonly Vector3 SaloonColour = ColourTemperature.Linear(4000.0);

    /// <summary>The luminance, cd/m2, of a saloon's strips, <paramref name="stripArea"/> m2 in all over a floor of
    /// <paramref name="floorArea"/> m2: the flux the design needs, over the strips' area, as above.</summary>
    public static float StripLuminance(float floorArea, float stripArea)
        => stripArea > 0f ? SaloonLux * floorArea / SaloonUtilisation / (MathF.PI * stripArea) : 0f;

    /// <summary>The liner's luminance, cd/m2: the aisle's 108 lx (the specification's floor figure) on a surface of
    /// <see cref="LinerAlbedo"/>, as a diffuse wall shines it back.</summary>
    public static float LinerLuminance => 108f * LinerAlbedo / MathF.PI;

    /// <summary>A pop-up pod's length behind its face, m: the cover's 0.30 m along the bonnet less the face's set-back
    /// (docs/VEHICLE_OUTLINES.md part A section 9, cover s=2.85..3.15).</summary>
    public const float PodLength = 0.22f;

    // Pods' keys stand clear of the lamps', the bar's, the saloon's and the doors'.
    private const int PodKey = 5_000;

    // A raised pop-up lamp's pod: a box of the body's colour (a door part takes the door's paint) from a little under
    // the bonnet to just over the face, the face's back half in its front.
    private static Part Pod(CarFittings.Lamp lamp, int key)
    {
        const float sunk = 0.02f, lip = 0.01f, side = 0.015f;
        float foot = lamp.At.Y - lamp.Height / 2f - lamp.Raised - sunk, head = lamp.At.Y + lamp.Height / 2f + lip;
        float front = lamp.At.Z - Math.Sign(lamp.At.Z) * 0.005f;
        var size = new Vector3(lamp.Width + 2f * side, head - foot, PodLength);
        var at = new Vector3(lamp.At.X, (head + foot) / 2f, front - Math.Sign(lamp.At.Z) * PodLength / 2f);
        return new Part(key, PartKind.Door, size, at, Quaternion.Identity, default, 0f);
    }

    /// <summary>A lamp face's luminance, cd/m²: its intensity over its area, as a face that glows evenly does.</summary>
    public static float Luminance(float candela, float area) => area > 0f ? candela / area : 0f;

    /// <summary>
    /// The faces of a body's lamps and bar as parts, keyed from <paramref name="key"/>: each lamp's lens, glowing when
    /// <paramref name="state"/> has it on; the bar only when <paramref name="state"/> has one.
    /// </summary>
    public static void Faces(CarFittings.Fit fit, State state, int key, List<Part> into)
    {
        for (int i = 0; i < fit.Lamps.Count; i++)
        {
            var lamp = fit.Lamps[i];
            var size = new Vector3(lamp.Width, lamp.Height, CarFittings.FaceDepth);
            bool signalling = state.Indicator != 0 && lamp.Side == state.Indicator;
            float flashed = signalling && state.IndicatorLit ? 1f : 0f;
            float candela = lamp.Kind switch
            {
                CarFittings.LampKind.Head => state.Lamps ? HeadCandela : 0f,
                // A tail lamp that is its side's indicator too flashes on one filament, which the stop lamp shares.
                CarFittings.LampKind.Tail when signalling && !fit.RearIndicators
                    => (state.Lamps ? TailCandela : 0f) + flashed * RearIndicatorCandela,
                CarFittings.LampKind.Tail => (state.Lamps ? TailCandela : 0f) + (state.Braking ? StopCandela : 0f),
                CarFittings.LampKind.Indicator => flashed * (lamp.At.Z < 0f ? RearIndicatorCandela : FrontIndicatorCandela),
                _ => state.Reversing ? ReverseCandela : 0f,
            };
            if ((lamp.Hidden || lamp.Recessed) && candela <= 0f) continue;
            var (lens, glow) = lamp.Kind switch
            {
                CarFittings.LampKind.Tail => (RedLens, Red),
                CarFittings.LampKind.Indicator => (AmberLens, Amber),
                _ => (ClearLens, HeadColour),
            };
            // A light's own lens casts no shadow, as a street lamp's does not: it lies on the shell, whose shadow it is.
            into.Add(new Part(key + i, PartKind.Lamp, size, lamp.At, Quaternion.Identity, lens, LensRoughness, glow,
                              Luminance(candela, lamp.Width * lamp.Height), CastsShadow: false));
            if (lamp.Raised > 0f) into.Add(Pod(lamp, key + PodKey + i));
        }
        if (!LabNoSaloon && fit.Saloon is { } saloon)
        {
            // The liner is there by day too (the street no longer shows through the windows); with the lamps on it
            // shines, and the strips with it.
            float stripArea = 0f;
            foreach (var p in saloon.Panels) if (p.Kind == CarFittings.SaloonKind.Strip) stripArea += p.Size.X * p.Size.Z;
            float strip = state.Lamps ? StripLuminance(saloon.Width * saloon.Length, stripArea) : 0f;
            for (int i = 0; i < saloon.Panels.Count; i++)
            {
                var p = saloon.Panels[i];
                var (colour, luminance) = p.Kind switch
                {
                    CarFittings.SaloonKind.Strip => (Vector3.One, strip),
                    CarFittings.SaloonKind.Liner => (LinerColour, state.Lamps ? LinerLuminance : 0f),
                    CarFittings.SaloonKind.LinerLow => (LinerColour, state.Lamps ? LinerLuminance * LinerLowFraction : 0f),
                    CarFittings.SaloonKind.Seat => (SeatColour, 0f),
                    _ => (RailColour, 0f),
                };
                into.Add(new Part(key + fit.Lamps.Count + 2 + i, PartKind.Lamp, p.Size, p.At, Quaternion.Identity,
                                  colour, 0.8f, SaloonColour, luminance, CastsShadow: false));
            }
        }
        if (state.Flash is not { } flash) return;
        var bar = fit.Roof;
        var halfSize = new Vector3(bar.Size.X / 2f, bar.Size.Y, bar.Size.Z);
        float faceArea = halfSize.X * halfSize.Y;
        foreach (int colour in new[] { 1, -1 })
        {
            // Red on the left, the driver's side where it is drawn; blue on the right.
            var at = bar.Centre + new Vector3(-colour * halfSize.X / 2f, 0f, 0f);
            into.Add(new Part(key + fit.Lamps.Count + (colour > 0 ? 0 : 1), PartKind.Lamp, halfSize, at, Quaternion.Identity,
                              colour > 0 ? RedLens : BlueLens, LensRoughness, colour > 0 ? Red : Blue,
                              flash == colour ? Luminance(BarCandela, faceArea) : 0f));
        }
    }

    /// <summary>A light a vehicle throws: a dipped beam's spot, or a light bar's flash as a point.</summary>
    /// <param name="Key">The vehicle's own name for it: its id, and which light.</param>
    /// <param name="Axis">A spot's direction; zero for a point.</param>
    /// <param name="Shadows">Whether it casts shadows: only the nearest cars' beams do (<see cref="BeamsShadowed"/>).</param>
    public readonly record struct Light(long Key, Vector3 At, Vector3 Axis, float Candela, float InnerRadians,
                                        float OuterRadians, float FalloffMetres, Vector3 Colour, bool Shadows = false)
    {
        public bool IsSpot => Axis != Vector3.Zero;
    }

    /// <summary>
    /// A vehicle's two dipped beams, in the world: each a spot from its head lamp's face, its upper edge on R112's
    /// cut-off and full from the 50 m points down, so nothing of it lights above the horizontal. A cone cannot draw
    /// the cut-off's rise on the near side (the 15° kink 75R sits under), so 75R itself is left at the cone's edge.
    /// </summary>
    public static void Beams(int id, CarFittings.Fit fit, Vector3 position, Quaternion rotation, List<Light> into, bool shadows = false)
    {
        float outer = BeamHalfAngle;
        float inner = MathF.Max(0f, outer - FullBelowCutOffRadians);
        float down = outer + CutOffRadians;
        // Pitched down about the body's x: forward and down, then turned with the body.
        var local = new Vector3(0f, -MathF.Sin(down), MathF.Cos(down));
        var axis = Vector3.Normalize(Vector3.Transform(local, rotation));
        int n = 0;
        foreach (var lamp in fit.Lamps)
        {
            if (lamp.Kind != CarFittings.LampKind.Head) continue;
            var at = position + Vector3.Transform(lamp.At + new Vector3(0f, 0f, CarFittings.FaceDepth), rotation);
            into.Add(new Light((long)id * 4 + n++, at, axis, HeadCandela, inner, outer, BeamReachMetres, HeadColour, shadows));
        }
    }

    /// <summary>The vehicle a light's key names: each vehicle has four keys, its id times four and up.</summary>
    public static int BodyOf(long key) => (int)(key >> 2);

    /// <summary>A vehicle's light bar flashing <paramref name="flash"/> (+1 red, -1 blue), as one point light from the
    /// middle of the bar.</summary>
    public static Light BarLight(int id, CarFittings.Fit fit, Vector3 position, Quaternion rotation, int flash)
        => new((long)id * 4 + 2, position + Vector3.Transform(fit.Roof.Centre, rotation), Vector3.Zero, BarCandela, 0f, 0f,
               BarReachMetres, flash > 0 ? Red : Blue);

    /// <summary>
    /// The vehicles whose lights are drawn: the <paramref name="count"/> nearest of <paramref name="candidates"/>, except
    /// that one drawn last time stays while it is among the nearest twice that many, so two cars at nearly one distance
    /// do not trade their lights from frame to frame. <paramref name="drawn"/> is kept for the next call.
    /// </summary>
    public static void Choose(IReadOnlyList<(int Id, float Distance)> candidates, int count, HashSet<int> drawn)
    {
        var order = candidates.OrderBy(c => c.Distance).ThenBy(c => c.Id).Select(c => c.Id).ToList();
        var keep = new HashSet<int>();
        for (int i = 0; i < order.Count && i < 2 * count && keep.Count < count; i++)
            if (drawn.Contains(order[i])) keep.Add(order[i]);
        for (int i = 0; i < order.Count && keep.Count < count; i++) keep.Add(order[i]);
        drawn.Clear();
        drawn.UnionWith(keep);
    }

    /// <summary>How far ahead of a vehicle the road its dipped beams light is taken to be, metres: the cone reaches the
    /// road some 3 m ahead and lights it to beyond 30 m, so this is the stretch an eye sees lit.</summary>
    public const float PoolMetres = 10f;

    // Added to the rank of a beam whose lit road is outside the view but in front of the eye, and of one wholly behind
    // it, so every beam in view ranks before the first and the first before the second.
    private const float OutsideViewMetres = 500f, BehindMetres = 1000f;

    /// <summary>How wide the cone is in which a lit road counts as in view, degrees either side of the line of sight:
    /// the camera's 60° vertical field on a 16:9 window is 46° either side, and this is wider so a beam is not taken
    /// away or put on as its road crosses the edge of the picture.</summary>
    public const float ViewHalfAngleDegrees = 55f;

    private static readonly float ViewCosine = MathF.Cos(ViewHalfAngleDegrees * MathF.PI / 180f);

    // A road this close to the eye is in view whatever way it points: the car the eye sits in lights the road from it.
    private const float AtTheEyeMetres = 2f;

    /// <summary>
    /// Where a vehicle's beams come in the order they are drawn in (<see cref="Choose"/>): the distance from
    /// <paramref name="eye"/> to the road they light, the line from the vehicle to <see cref="PoolMetres"/> ahead of it,
    /// so the car the eye sits in comes first. Every one whose road has a point inside the cone of
    /// <see cref="ViewHalfAngleDegrees"/> about <paramref name="forward"/> comes before the rest, in front or beside
    /// the eye, and those lighting the road behind it last. A crossroads seen from its middle shows the cars of both
    /// streets, and ranked by the vehicle alone, or by the road in front only, the cars beside and behind the eye took
    /// every beam and the cars in view lit nothing. A zero <paramref name="forward"/> takes the whole round as in view.
    /// </summary>
    public static float BeamRank(Vector3 eye, Vector3 forward, Vector3 position, Quaternion rotation)
    {
        var ahead = Vector3.Transform(Vector3.UnitZ, rotation) * PoolMetres;
        float along = Math.Clamp(Vector3.Dot(eye - position, ahead) / (PoolMetres * PoolMetres), 0f, 1f);
        var nearest = position + ahead * along;
        float distance = Vector3.Distance(eye, nearest);
        if (forward == Vector3.Zero) return distance;
        if (distance < AtTheEyeMetres || InView(eye, forward, nearest) || InView(eye, forward, position)
            || InView(eye, forward, position + ahead * 0.5f) || InView(eye, forward, position + ahead))
            return distance;
        return distance + (Vector3.Dot(position + ahead - eye, forward) < 0f ? BehindMetres : OutsideViewMetres);
    }

    // Whether a point lies within the view's cone.
    private static bool InView(Vector3 eye, Vector3 forward, Vector3 point)
    {
        var to = point - eye;
        float length = to.Length();
        return length > 0f && Vector3.Dot(to, forward) >= ViewCosine * length * forward.Length();
    }

    /// <summary>How many vehicles' dipped beams are drawn at once: two spots each, so 32, beside the street lamps'
    /// sixteen shadowed ones (<see cref="LampField.Drawn"/>), which they never take from. An unshadowed spot costs
    /// little in Filament's froxel grid, whose limit is about 256 lights; the shadow maps are the cost, and only
    /// <see cref="BeamsShadowed"/> of the cars have them. Sixteen covers the cars in view at a crossroads.</summary>
    public const int BeamsDrawn = 16;

    /// <summary>How many of those vehicles' beams cast shadows, the first by <see cref="BeamRank"/>: a shadow map each, 512 texels a side,
    /// beside the street lamps' sixteen and the sun's four cascades, well inside Filament's 64. A driver's own car is
    /// always first.</summary>
    public const int BeamsShadowed = 2;

    /// <summary>Which of the vehicles whose beams are <paramref name="drawn"/> cast shadows: the
    /// <see cref="BeamsShadowed"/> first, by <paramref name="candidates"/>' ranks.</summary>
    public static HashSet<int> Shadowed(IReadOnlyList<(int Id, float Distance)> candidates, IReadOnlySet<int> drawn)
        => candidates.Where(c => drawn.Contains(c.Id)).OrderBy(c => c.Distance).ThenBy(c => c.Id)
                     .Take(BeamsShadowed).Select(c => c.Id).ToHashSet();

    /// <summary>How many light bars throw their flash at once: one point each.</summary>
    public const int BarsDrawn = 2;

    /// <summary>
    /// A car door's swing (stage 6 step 7), radians open, <paramref name="since"/> seconds after it began to open and
    /// shut again at <paramref name="closeAfter"/>, when its slam sounds: the server's figures, 63° (1.1 rad) open eased
    /// over 0.8 s, and shut through that at a firm push's constant speed over the last 0.5 s (OccupancyService). Nought
    /// before and after.
    /// </summary>
    public static float DoorAngle(double since, double closeAfter)
    {
        if (!(since > 0.0) || since >= closeAfter) return 0f;
        double shutFrom = Math.Max(0.0, closeAfter - DoorShutSeconds);
        double openAt = Opened(Math.Min(since, shutFrom));
        if (since <= shutFrom) return (float)openAt;
        return (float)(openAt * (closeAfter - since) / (closeAfter - shutFrom));
    }

    // The swing out, eased to a stop at the stay as a hand slows it.
    private static double Opened(double t)
    {
        double x = Math.Clamp(t / DoorOpenSeconds, 0.0, 1.0);
        return DoorOpenRadians * (1.0 - (1.0 - x) * (1.0 - x));
    }

    /// <summary>The server's car door figures (OccupancyService.CarDoorSounds): the open, its swing's seconds, and the
    /// shut's seconds.</summary>
    public const double DoorOpenRadians = 1.1, DoorOpenSeconds = 0.8, DoorShutSeconds = 0.5;

    /// <summary>A door's middle is this far forward of its latch, m, as the server puts its sounds (half a 1 m door).</summary>
    public const float LatchToMiddle = 0.5f;

    /// <summary>The dark of a car's inside, seen through a door left open (linear). An ESTIMATE.</summary>
    public static readonly Vector3 Inside = new(0.02f, 0.02f, 0.02f);
}
