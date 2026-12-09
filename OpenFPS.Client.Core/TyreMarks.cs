using System.Numerics;
using OpenFPS.Materials;
using OpenFPS.Physics;
using OpenFPS.Sound;

namespace OpenFPS.Client.Core;

/// <summary>
/// The rubber sliding wheels lay on the road, for the picture to draw (docs/GRAPHICS.md 7.3, stage 5 step 4). Each
/// client lays the marks of the wheels it saw slide, from what each wheel already sends (<see cref="WheelState"/>), so
/// nothing goes on the wire and two players see the marks each of them saw.
///
/// <para>A wheel lays rubber while it slides: its demand past 1, which the physics sets once its force is past the
/// friction circle or its slip angle past the peak of its tyre's curve. A sliding tyre works against the road with its
/// friction, mu N, and the patch slides sqrt(kappa^2 + tan^2 alpha) metres for each metre it is carried, so each square
/// metre of road under a strip of the tyre's width takes mu N sqrt(kappa^2 + tan^2 alpha) / width joules. How much of
/// the road its rubber covers is 1 - exp(-E / <see cref="RubberJoulesPerSquareMetre"/>), and the strips of each pass
/// cover what the last left. Rubber is laid on a coherent surface only: loose or icy ground shears instead
/// (<see cref="RoadSurfaces.StickSlipOf"/>), and its tracks wait for the physics of soft ground.</para>
///
/// <para>A mark fades as traffic and weather wear it: by half for each <see cref="HalfLifeDays"/> of a clock that runs
/// with the game's days, <see cref="RainWear"/> times as fast while it rains. Only the picture reads it, so it is the
/// client's and not in the wire's hash.</para>
/// </summary>
public sealed class TyreMarks
{
    /// <summary>An estimate, for the eye to judge: the friction work on a square metre of road that leaves a strip
    /// of rubber covering 63% of it. A car's locked wheel on dry asphalt does about 15 kJ/m² (0.85 of a 3.5 kN load
    /// over a 205 mm tyre), and lays a plainly dark mark; no published figure gives the cover for a work.</summary>
    public const float RubberJoulesPerSquareMetre = 15_000f;

    /// <summary>How far a wheel goes between the corners of its strip, m: a little longer than a car's contact patch,
    /// so a strip bends with the slide it follows.</summary>
    public const float StepMetres = 0.2f;

    /// <summary>How far over the road a strip lies, m: enough that the road never shows through it at a distance.</summary>
    public const float LiftMetres = 0.01f;

    /// <summary>A jump wider than this, m, starts a new strip: a vehicle snapped back or seen again.</summary>
    public const float BreakMetres = 3f;

    /// <summary>A strip less covered than this is not laid: a slide too light to see.</summary>
    public const float LeastCover = 0.01f;

    /// <summary>The most quads kept: past this the oldest give way, about 3 km of strip.</summary>
    public const int Capacity = 16_384;

    /// <summary>An estimate, for the eye to judge: a mark on a road keeps half its rubber for a week of game days.
    /// Accident reconstruction finds them days to weeks after a slide.</summary>
    public const float HalfLifeDays = 7f;

    /// <summary>An estimate, for the eye to judge: how much faster a wet road wears its marks than a dry one.</summary>
    public const float RainWear = 3f;

    /// <summary>One quad of a strip: its start's two sides, then its end's, where they lie (the engine's frame); the
    /// cover the rubber gives at each end; and the wear clock it was laid at.</summary>
    public readonly record struct Quad(Vector3 StartLeft, Vector3 StartRight, Vector3 EndLeft, Vector3 EndRight,
                                       float StartCover, float EndCover, float LaidAt);

    private sealed class Track
    {
        public Vector3 At, Left, Right;
        public bool Edged;
        public float Cover;
        public double Time;
    }

    private readonly Dictionary<(int Id, int Wheel), Track> _tracks = new();
    private readonly List<Quad> _laid = new();
    private readonly object _lock = new();
    private double _wear;
    private int _generation;

    /// <summary>The wear clock, in worn days.</summary>
    public double Wear => Volatile.Read(ref _wear);

    /// <summary>How many times the marks have been cleared: a reader that drew an older one draws none of it now.</summary>
    public int Generation => Volatile.Read(ref _generation);

    /// <summary>Runs the wear clock on by <paramref name="gameDays"/>, faster while it rains.</summary>
    public void Advance(double gameDays, float rainMmPerHour)
    {
        if (!(gameDays > 0.0)) return;
        Volatile.Write(ref _wear, _wear + gameDays * (rainMmPerHour > 0f ? RainWear : 1f));
    }

    /// <summary>Takes away every mark, as on a new map.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _tracks.Clear();
            _laid.Clear();
            Interlocked.Increment(ref _generation);
        }
    }

    /// <summary>
    /// How much of the road a wheel's rubber covers as it passes: none unless it slides on a coherent surface.
    /// <paramref name="speedMps"/> is how fast it is carried over the road, which the wet grip falls with.
    /// </summary>
    public static float Cover(in WheelState wheel, TyreMechanics tyre, float widthMetres, float speedMps)
    {
        if (!(wheel.DemandFraction > 1f) || wheel.LoadDaN == 0 || !(widthMetres > 0f)) return 0f;
        byte surface = wheel.Surface;
        if (RoadSurfaces.StickSlipOf(surface) < 1f) return 0f;
        float kappa = wheel.SlipRatioValue, tan = MathF.Tan(wheel.SlipAngleRad);
        float slide = MathF.Sqrt(kappa * kappa + tan * tan);
        float mu = tyre.PeakGripG * RoadSurfaces.GripOf(surface)
                 * RoadGripLaw.GripFactor(surface, wheel.WaterMm, speedMps, tyre.InflationKPa, tyre.TreadDepthMm);
        float work = mu * wheel.LoadNewtons * slide / widthMetres;
        return 1f - MathF.Exp(-work / RubberJoulesPerSquareMetre);
    }

    /// <summary>
    /// Follows the wheels of vehicle <paramref name="id"/>, at <paramref name="position"/> turned by
    /// <paramref name="rotation"/>, at <paramref name="nowSeconds"/>: a wheel sliding lays its strip on from where it
    /// was, a wheel rolling ends it. <paramref name="states"/> are the wire's, in <paramref name="fits"/>' order.
    /// </summary>
    public void Lay(int id, Vector3 position, Quaternion rotation, TyreMechanics tyre, VehicleWheels.Fit[] fits,
                    WheelState[]? states, double nowSeconds)
    {
        lock (_lock)
        {
            float wear = (float)_wear;
            Vector3 up = Vector3.UnitY;
            for (int i = 0; i < fits.Length; i++)
            {
                var key = (id, i);
                var fit = fits[i];
                var state = states is { } given && i < given.Length ? given[i] : default;
                var contact = position + Vector3.Transform(new Vector3(fit.X, state.TravelMetres, fit.Z), rotation)
                            + up * LiftMetres;
                _tracks.TryGetValue(key, out var track);
                double seconds = track != null ? nowSeconds - track.Time : 0.0;
                float travelled = track != null ? Vector3.Distance(contact, track.At) : 0f;
                float speed = seconds > 1e-3 ? travelled / (float)seconds : 0f;
                float cover = Cover(state, tyre, fit.Width, speed);
                if (cover < LeastCover) { _tracks.Remove(key); continue; }
                if (track == null || travelled > BreakMetres)
                {
                    _tracks[key] = new Track { At = contact, Cover = cover, Time = nowSeconds };
                    continue;
                }
                var run = contact - track.At;
                run -= Vector3.Dot(run, up) * up;
                float along = run.Length();
                if (along < StepMetres) continue;
                var side = Vector3.Cross(run / along, up) * (0.5f * fit.Width);
                var startLeft = track.Edged ? track.Left : track.At - side;
                var startRight = track.Edged ? track.Right : track.At + side;
                var endLeft = contact - side;
                var endRight = contact + side;
                _laid.Add(new Quad(startLeft, startRight, endLeft, endRight, track.Cover, cover, wear));
                // Past the room the oldest give way, so the list never holds more than one ring's worth.
                if (_laid.Count > Capacity) _laid.RemoveRange(0, _laid.Count - Capacity);
                track.At = contact;
                track.Left = endLeft;
                track.Right = endRight;
                track.Edged = true;
                track.Cover = cover;
                track.Time = nowSeconds;
            }
        }
    }

    /// <summary>Ends the strips of every vehicle not in <paramref name="seen"/>: one gone from view lays nothing.</summary>
    public void Keep(IReadOnlySet<int> seen)
    {
        lock (_lock)
        {
            foreach (var key in _tracks.Keys.Where(k => !seen.Contains(k.Id)).ToList()) _tracks.Remove(key);
        }
    }

    /// <summary>Moves the quads laid since the last call into <paramref name="into"/>, oldest first.</summary>
    public void Take(List<Quad> into)
    {
        lock (_lock)
        {
            into.AddRange(_laid);
            _laid.Clear();
        }
    }
}
