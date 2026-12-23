using System.Numerics;
using OpenFPS.Audio.Data;
using OpenFPS.Acoustics;

namespace OpenFPS.Audio.Acoustics;

/// <summary>
/// A vehicle standing between you and a sound, as a barrier (Maekawa 1968): the extra distance round the
/// easiest edge, in wavelengths, sets the loss, so a bus takes most of the top off a car behind it and
/// little of the bottom. The acoustic scene holds only what does not move, so without this the car was
/// heard as though the bus were glass. Every frame, for every voiced source: a handful of box tests.
/// </summary>
public static class VehicleShadow
{
    /// <summary>Bands the mixer's three-band EQ is centred on, Hz.</summary>
    private const float LowHz = 150f, MidHz = 1000f, HighHz = 4000f;

    /// <summary>
    /// dB. An infinite thin screen reaches 20-25; field measurements of a lorry between a road and a
    /// microphone come out around ten to fifteen (a gap under it, and sound round both ends).
    /// </summary>
    private const float MaxLossDb = 15f;

    /// <summary>Smaller is not worth asking about: a person, a mower.</summary>
    private const float MinVolumeCubicMetres = 2.5f;

    /// <summary>Ground clearance.</summary>
    private const float UnderbodyMetres = 0.2f;

    /// <summary>
    /// Takes what the vehicles between <paramref name="listener"/> and <paramref name="source"/> cost off
    /// the path's three bands; <paramref name="sourceId"/> and <paramref name="ridingId"/> are never a
    /// barrier. Returns the high band's loss, dB, for diagnostics. A vehicle <paramref name="inScene"/> holds
    /// is a body in the acoustic scene (VehicleShells) and is left to it.
    /// </summary>
    public static float Apply(ref AcousticPathData path, IAcousticWorld world, int sourceId,
                              Vector3 source, Vector3 listener, int ridingId, VehicleShells.Snapshot? inScene = null)
    {
        float low = 0f, mid = 0f, high = 0f;
        var through = new Vector3(path.ThroughLow, path.ThroughMid, path.ThroughHigh);
        bool leaking = false;
        for (int i = 0, n = world.MovingCount; i < n; i++)
        {
            var body = world.MovingAt(i);
            if (body.Id == sourceId || body.Id == ridingId) continue;
            if (!body.Solid) continue;
            var size = body.Size;
            if (size.X * size.Y * size.Z < MinVolumeCubicMetres) continue;
            float underside = OpenFPS.Models.ModelKindTable.TrailerPreset(body.SoundId) is not null
                ? OpenFPS.Physics.TrailerGeometry.UndersideMetres : UnderbodyMetres;
            float detour = Detour(body.Position, body.Rotation, size, listener, source, underside);
            if (detour <= 0f) continue;
            if (inScene != null && inScene.TryKind(body.Id, out string kind))
            {
                // A body in the scene passes sound through its glass and panels, and the scene counts that. It has
                // no diffraction, so the sound that goes round and over it is added here, as power beside what
                // went through: the share that crossed the scene, which holds the through-body share T, becomes
                // sqrt(T^2 + d^2) / T times itself, d the barrier's gain, never more than the whole (1 / T).
                leaking = true;
                Leak(ref through, kind, detour);
                continue;
            }
            // Barriers do not add in the field, but a second one in a line of traffic takes something
            // more: the worst plus a little of the rest.
            low = Combine(low, Loss(detour, LowHz));
            mid = Combine(mid, Loss(detour, MidHz));
            high = Combine(high, Loss(detour, HighHz));
        }
        // Only the straight line through the scene crossed the body: a way round a building or in by a door
        // never held its T, and raised by 1/T a lorry behind Selby House was played at +37 dB (2026-12-14).
        if (leaking)
        {
            float v = path.SceneVisibility;
            path.EqLow = MathF.Max(path.EqLow, MathF.Min(1f, v + through.X));
            path.EqMid = MathF.Max(path.EqMid, MathF.Min(1f, v + through.Y));
            path.EqHigh = MathF.Max(path.EqHigh, MathF.Min(1f, v + through.Z));
        }
        if (high <= 0f) return 0f;
        path.EqLow *= DbToGain(-low);
        path.EqMid *= DbToGain(-mid);
        path.EqHigh *= DbToGain(-high);
        return high;
    }

    /// <summary>
    /// What goes round a body the scene holds, put back on the share of the path that crossed the scene. A line through a body crosses
    /// its shell twice, which the scene takes at 1.5 times the closed cabin's loss (SteamAudioScene.ShellCrossingExponent),
    /// so the through-body gain is known per band. A body with no cabin is a thin panel and left alone.
    /// </summary>
    private static void Leak(ref Vector3 through, string kind, float detour)
    {
        (float Low, float Mid, float High) loss;
        if (OpenFPS.Sound.TrailerProfile.Knows(kind))
        {
            // The trailer's box is its stage-5 shell recipe: thin aluminium skin and oak floor over open air beneath.
            loss = VehicleShells.TrailerCrossingLossDb(kind);
        }
        else
        {
            OpenFPS.Sound.VehicleProfile profile;
            try { profile = OpenFPS.Models.MachineRegistry.VehicleFor(kind); }
            catch (Exception) { return; }
            loss = CabinWalls.LossDb(profile, 0f, 0f);
        }
        if (loss.Low >= 0f && loss.Mid >= 0f && loss.High >= 0f) return;
        float Boost(float lossDb, float hz)
        {
            float through = DbToGain(1.5f * lossDb);
            float round = DbToGain(-Loss(detour, hz));
            return MathF.Min(1f / through, MathF.Sqrt(through * through + round * round) / through);
        }
        through.X *= Boost(loss.Low, LowHz);
        through.Y *= Boost(loss.Mid, MidHz);
        through.Z *= Boost(loss.High, HighHz);
    }

    /// <summary>Maekawa: 10 log10(3 + 20 N) for a Fresnel number N = 2 delta / lambda, capped.</summary>
    internal static float Loss(float detourMetres, float hz)
    {
        float n = 2f * detourMetres * hz / 343f;
        return MathF.Min(MaxLossDb, 10f * MathF.Log10(3f + 20f * n) - 4.77f);   // 0 dB at grazing
    }

    private static float Combine(float worst, float next)
        => MathF.Max(worst, next) + 0.25f * MathF.Min(worst, next);

    private static float DbToGain(float db) => MathF.Pow(10f, db / 20f);

    /// <summary>
    /// How much further sound must go to get round a box that stands across the straight line, over
    /// its roof or round either end, whichever is least. Zero if the line misses it.
    /// </summary>
    internal static float Detour(Vector3 restsAt, Quaternion rotation, Vector3 size, Vector3 a, Vector3 b,
                                 float underside = UnderbodyMetres)
    {
        var inv = Quaternion.Inverse(rotation);
        var half = new Vector3(size.X * 0.5f, (size.Y - underside) * 0.5f, size.Z * 0.5f);
        var centre = restsAt + Vector3.Transform(new Vector3(0f, underside + half.Y, 0f), rotation);
        var la = Vector3.Transform(a - centre, inv);
        var lb = Vector3.Transform(b - centre, inv);
        if (!Clip(la, lb, half, out float t0, out float t1)) return 0f;
        // Neither end may be inside it: a source in a car is that car's business, and the listener's
        // own seat is excluded by id.
        if (t0 <= 1e-4f || t1 >= 1f - 1e-4f) return 0f;

        var entry = Vector3.Lerp(la, lb, t0);
        var exit = Vector3.Lerp(la, lb, t1);
        float direct = Vector3.Distance(la, lb);

        float Via(Vector3 p, Vector3 q) => Vector3.Distance(la, p) + Vector3.Distance(p, q) + Vector3.Distance(q, lb) - direct;

        var over = Via(new Vector3(entry.X, half.Y, entry.Z), new Vector3(exit.X, half.Y, exit.Z));
        return MathF.Max(0f, MathF.Min(over, RoundInPlan(la, lb, half) - direct));
    }

    /// <summary>
    /// The shortest way round the box seen from above: every chain of up to three of its corners, each leg
    /// outside it. Pushing the entry and exit points out to a face, as this once did, gave a broadside line
    /// a detour of nothing, and a bus cast no shadow on a level line.
    /// </summary>
    private static float RoundInPlan(Vector3 a, Vector3 b, Vector3 half)
    {
        // Corner k of the footprint, counter-clockwise from (-x, -z).
        float Cx(int k) => k == 1 || k == 2 ? half.X : -half.X;
        float Cz(int k) => k >= 2 ? half.Z : -half.Z;
        float total = Vector3.Distance(a, b);
        // A point on the route at a corner, at the height the straight line has there.
        Vector3 At(int k, float frac) => new(Cx(k), a.Y + (b.Y - a.Y) * frac, Cz(k));
        var inner = half * 0.999f;
        bool Clear(Vector3 p, Vector3 q) => !Clip(p, q, new Vector3(inner.X, float.MaxValue / 4, inner.Z), out _, out _);
        float best = float.MaxValue;
        for (int i = 0; i < 4; i++)
        {
            var p1 = At(i, 0.5f);
            if (Clear(a, p1) && Clear(p1, b)) best = MathF.Min(best, Vector3.Distance(a, p1) + Vector3.Distance(p1, b));
            for (int j = 0; j < 4; j++)
            {
                if (j == i) continue;
                var q1 = At(i, 0.33f); var q2 = At(j, 0.67f);
                if (Clear(a, q1) && Clear(q1, q2) && Clear(q2, b))
                    best = MathF.Min(best, Vector3.Distance(a, q1) + Vector3.Distance(q1, q2) + Vector3.Distance(q2, b));
                for (int k = 0; k < 4; k++)
                {
                    if (k == i || k == j) continue;
                    var r1 = At(i, 0.25f); var r2 = At(j, 0.5f); var r3 = At(k, 0.75f);
                    if (Clear(a, r1) && Clear(r1, r2) && Clear(r2, r3) && Clear(r3, b))
                        best = MathF.Min(best, Vector3.Distance(a, r1) + Vector3.Distance(r1, r2)
                                             + Vector3.Distance(r2, r3) + Vector3.Distance(r3, b));
                }
            }
        }
        return best == float.MaxValue ? total : best;
    }

    private static bool Clip(Vector3 a, Vector3 b, Vector3 half, out float t0, out float t1)
    {
        var d = b - a;
        t0 = 0f; t1 = 1f;
        for (int i = 0; i < 3; i++)
        {
            float ai = i == 0 ? a.X : i == 1 ? a.Y : a.Z;
            float di = i == 0 ? d.X : i == 1 ? d.Y : d.Z;
            float hi = i == 0 ? half.X : i == 1 ? half.Y : half.Z;
            if (MathF.Abs(di) < 1e-6f) { if (ai < -hi || ai > hi) return false; continue; }
            float ta = (-hi - ai) / di, tb = (hi - ai) / di;
            if (ta > tb) (ta, tb) = (tb, ta);
            t0 = MathF.Max(t0, ta); t1 = MathF.Min(t1, tb);
            if (t0 > t1) return false;
        }
        return true;
    }
}
