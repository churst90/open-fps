using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Physics;

/// <summary>How much of the weather's wind reaches a point, and how far the nearest solid upwind is.</summary>
public readonly record struct AirShelterReading(float Factor, float NearestMetres)
{
    /// <summary>Nothing upwind: the weather, exactly as it was.</summary>
    public static readonly AirShelterReading Open = new(0f, float.PositiveInfinity);
}

/// <summary>
/// The weather's wind falls behind solids (docs/PHYSICS_BOUNDARY.md 5.2 and 18.20, decision 4): eight
/// rays in a 90-degree fan upwind from a listener, the nearest solid's distance, and a smooth 0-to-1
/// factor. A wall within a metre is nearly full shelter and the open gives exactly the weather, so a
/// reader's weather-only answer cannot move. The fan is the only heavy part of the moving air: a
/// caller casts it off the thread that places sounds and keeps <see cref="AirShelterCache"/> for a
/// listener, which holds the answer for half a second or a metre of movement.
/// </summary>
public static class AirShelter
{
    /// <summary>The rays in the upwind fan, half of them either side of the way the air comes from.</summary>
    public const int Rays = 8;

    /// <summary>How wide the fan opens, degrees.</summary>
    public const float FanDegrees = 90f;

    /// <summary>How far a ray looks, m: past a building's wake, short of the next block.</summary>
    public const float ReachMetres = 24f;

    /// <summary>A solid this close upwind is nearly full shelter, m.</summary>
    public const float FullShelterMetres = 1f;

    /// <summary>A solid further than this upwind leaves the weather alone, m.</summary>
    public const float OpenMetres = 10f;

    /// <summary>
    /// The shelter at <paramref name="at"/> with the air coming from <paramref name="upwind"/> (a
    /// horizontal direction, need not be unit): the nearest solid's distance across an eight-ray fan,
    /// smoothed so a wall within a metre is nearly full and the open is exactly nothing. No world is no
    /// shelter.
    /// </summary>
    public static AirShelterReading Cast(TriangleWorld? world, Vector3 at, Vector3 upwind, float reach = ReachMetres)
    {
        float sx = upwind.X, sz = upwind.Z;
        float length = MathF.Sqrt(sx * sx + sz * sz);
        if (world == null || world.InstanceCount == 0 || !(length > 1e-4f)) return AirShelterReading.Open;
        sx /= length; sz /= length;

        float nearest = float.PositiveInfinity;
        var filter = default(AcceptAll);
        for (int i = 0; i < Rays; i++)
        {
            float degrees = -0.5f * FanDegrees + FanDegrees * i / (Rays - 1);
            float a = degrees * MathF.PI / 180f;
            float c = MathF.Cos(a), s = MathF.Sin(a);
            // Turn the upwind direction about the vertical, east and north.
            var d = new Vector3(sx * c - sz * s, 0f, sx * s + sz * c);
            if (world.Closest(at, d, reach, GeometryLayers.Sight, RayFaces.Front, ref filter, out var hit)
                && hit.T < nearest)
                nearest = hit.T;
        }
        if (!float.IsFinite(nearest)) return AirShelterReading.Open;

        // Smooth from full shelter at a metre to none at ten: the ear judges the shape, the figures
        // only place the ends.
        float t = Math.Clamp((nearest - FullShelterMetres) / (OpenMetres - FullShelterMetres), 0f, 1f);
        float factor = 1f - t * t * (3f - 2f * t);
        return new AirShelterReading(factor, nearest);
    }
}

/// <summary>
/// A listener's shelter, kept while the world, the place, the way the air comes from and half a second
/// of time hold (docs/PHYSICS_BOUNDARY.md 18.20, decision 4). The world's version tells a new world
/// from an old one, so a moved door or a new tile casts again.
/// </summary>
public sealed class AirShelterCache
{
    /// <summary>How long a reading is kept, s.</summary>
    public const double HoldSeconds = 0.5;

    /// <summary>How far a listener may move and keep it, m.</summary>
    public const float MoveMetres = 1f;

    private long _worldVersion = -1;
    private Vector3 _at, _upwind;
    private double _seconds = double.NegativeInfinity;
    private AirShelterReading _reading = AirShelterReading.Open;

    /// <summary>How many fans have been cast: the cost, and what a test counts.</summary>
    public int Casts { get; private set; }

    /// <summary>The shelter at a listener now, cast again only when the world, the place, the wind's
    /// way or half a second has changed.</summary>
    public AirShelterReading At(TriangleWorld? world, Vector3 at, Vector3 upwind, double seconds)
    {
        float sx = upwind.X, sz = upwind.Z;
        float length = MathF.Sqrt(sx * sx + sz * sz);
        if (length > 1e-4f) { sx /= length; sz /= length; }
        bool sameWorld = _worldVersion == (world?.Version ?? -1);
        bool samePlace = Vector3.DistanceSquared(at, _at) < MoveMetres * MoveMetres;
        bool sameWind = sx * _upwind.X + sz * _upwind.Z > MathF.Cos(5f * MathF.PI / 180f);
        bool sameMoment = seconds - _seconds < HoldSeconds && seconds >= _seconds;
        if (sameWorld && samePlace && sameWind && sameMoment) return _reading;

        _reading = AirShelter.Cast(world, at, new Vector3(sx, 0f, sz));
        _worldVersion = world?.Version ?? -1;
        _at = at;
        _upwind = new Vector3(sx, 0f, sz);
        _seconds = seconds;
        Casts++;
        return _reading;
    }
}

/// <summary>
/// One client's moving air as a reader sees it (docs/PHYSICS_BOUNDARY.md 5.2 and 18.20): the weather
/// plus the movers near its listeners, and how much of the weather reaches them. Built off the thread
/// that places sounds and swapped in whole, so a reader on the mixer thread never sees half a list. With
/// <see cref="WeatherShare"/> one and no movers a sample is exactly the weather's, bit for bit.
/// </summary>
public sealed class AirWorld
{
    /// <summary>The movers this world's listeners can hear.</summary>
    public readonly AirField Field;

    /// <summary>How much of the weather reaches the listeners, 0 (calm behind a building) to 1 (open).</summary>
    public readonly float WeatherShare;

    public AirWorld(AirField field, float weatherShare)
    {
        Field = field;
        WeatherShare = Math.Clamp(float.IsFinite(weatherShare) ? weatherShare : 0f, 0f, 1f);
    }

    /// <summary>The air at a point: the field's weather plus disturbances, held to the listeners' share.</summary>
    public AirSample Sample(WindWeather weather, Vector3 at, float heightAboveGround, double seconds)
    {
        var sample = Field.Sample(weather, at, heightAboveGround, seconds);
        if (WeatherShare >= 1f) return sample;
        float share = WeatherShare;
        return new AirSample(sample.At, sample.Seconds, sample.Velocity * share,
                             sample.Turbulence * share, sample.PressureDeviationPa * share);
    }

    /// <summary>The speed at a point, what a leaf or a flame feels.</summary>
    public float SpeedAt(WindWeather weather, float x, float heightMetres, float z, double seconds)
        => Sample(weather, new Vector3(x, heightMetres, z), heightMetres, seconds).Velocity.Length();
}
