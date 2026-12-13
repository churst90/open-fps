using System.Numerics;
using OpenFPS.Common.Components;

namespace OpenFPS.Client.Core;

/// <summary>
/// Where one thing is and how fast it moves, written in place. A concurrent dictionary of values this large (a
/// transform is 45 bytes) takes a new node for every write, 4 MB a second at a city login; a cell is made once and
/// written for as long as the thing lives. Readers take no lock: a write makes the sequence odd while it runs, and a
/// read that saw an odd sequence, or a different one at its end, reads again, so a reader sees a whole write and
/// never half of one, and the transform and velocity it gets belong together.
/// </summary>
internal sealed class PlacedThing
{
    private int _sequence;
    private Transform _transform;
    private Vector3 _velocity;
    private bool _hasVelocity;

    /// <summary>A cell standing at <paramref name="transform"/> with no velocity said yet.</summary>
    public PlacedThing(in Transform transform) => _transform = transform;

    /// <summary>Moves it, leaving the velocity as it was (a definition arriving).</summary>
    public void Put(in Transform transform)
    {
        lock (this)
        {
            Interlocked.Increment(ref _sequence);
            _transform = transform;
            Interlocked.Increment(ref _sequence);
        }
    }

    /// <summary>Moves it and gives it the velocity it has there (a frame's interpolation, a state).</summary>
    public void Put(in Transform transform, in Vector3 velocity)
    {
        lock (this)
        {
            Interlocked.Increment(ref _sequence);
            _transform = transform;
            _velocity = velocity;
            _hasVelocity = true;
            Interlocked.Increment(ref _sequence);
        }
    }

    /// <summary>Where it is, and its velocity if any state has set one (otherwise zero and <paramref name="said"/> false).</summary>
    public Transform Read(out Vector3 velocity, out bool said)
    {
        var spin = new SpinWait();
        while (true)
        {
            int before = Volatile.Read(ref _sequence);
            if ((before & 1) == 0)
            {
                var transform = _transform;
                velocity = _velocity;
                said = _hasVelocity;
                Interlocked.MemoryBarrier();
                if (Volatile.Read(ref _sequence) == before) return transform;
            }
            spin.SpinOnce();
        }
    }

    public Transform Transform => Read(out _, out _);

    /// <summary>Whether a state has set its velocity.</summary>
    public bool HasVelocity { get { Read(out _, out bool said); return said; } }
}
