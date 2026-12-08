using System.Numerics;
using OpenFPS.Geometry;

namespace OpenFPS.Graphics;

/// <summary>
/// Every lamp in a world, and which of them the picture draws from where the eye is (docs/GRAPHICS.md 7.1, stage 3
/// step 6). Filament draws a few shadowed spot lights well and a city's worth not at all, so the ones that light the
/// eye's surroundings most are drawn: those it can see first, by the light each puts on a surface facing it, then
/// those behind something, which still light the floor round a corner. Pure, so it runs on a niced thread.
/// </summary>
public sealed class LampField
{
    /// <summary>How many lamps are drawn at once, each with its own shadow map.</summary>
    public const int Drawn = 16;

    /// <summary>How many of the brightest are asked whether the eye can see them: rays are the cost.</summary>
    public const int Sighted = 64;

    /// <summary>One entity that may carry lamps, as the client's snapshot has it.</summary>
    public readonly record struct Fixture(int Id, string PrefabId, Vector3 At, Quaternion Turn, Vector3 Size);

    /// <summary>The lamps drawn from one place, and the light the ones in sight put on the eye, lux.</summary>
    public sealed record Lit(IReadOnlyList<Lamp> Lamps, double EyeLux);

    /// <summary>No lamps on, nothing on the eye.</summary>
    public static readonly Lit None = new(Array.Empty<Lamp>(), 0.0);

    /// <summary>Every lamp, as the fixtures lay them out.</summary>
    public IReadOnlyList<Lamp> All { get; }

    private LampField(List<Lamp> all) => All = all;

    /// <summary>The lamps the fixtures carry; anything not a lamp is passed over.</summary>
    public static LampField From(IEnumerable<Fixture> fixtures)
    {
        var all = new List<Lamp>();
        foreach (var f in fixtures) Lamps.Of(f.Id, f.PrefabId, f.At, f.Turn, f.Size, all);
        return new LampField(all);
    }

    /// <summary>
    /// Whether a lamp is lit: a street light by its photocell in <paramref name="ambientLux"/>, the light on a level
    /// surface outdoors, and in the morning or not; a room's lights always.
    /// </summary>
    public static bool IsOn(in Lamp lamp, double ambientLux, bool morning)
        => !lamp.Photocell || Photocell.IsOn(lamp.Id, ambientLux, morning);

    /// <summary>
    /// The lamps to draw at <paramref name="eye"/> and the light the visible ones put on it. With no world every lamp
    /// counts as seen.
    /// </summary>
    public Lit Choose(Vector3 eye, double ambientLux, bool morning, TriangleWorld? world)
    {
        var lit = new List<(int Index, double Lux)>();
        for (int i = 0; i < All.Count; i++)
        {
            var lamp = All[i];
            if (!IsOn(lamp, ambientLux, morning)) continue;
            double lux = lamp.IlluminanceFacing(eye);
            if (lux > Lamp.FadeLux) lit.Add((i, lux));
        }
        if (lit.Count == 0) return None;
        lit.Sort((a, b) => b.Lux.CompareTo(a.Lux));

        var accept = new AcceptAll();
        var seen = new List<Lamp>(Drawn);
        var hidden = new List<Lamp>(Drawn);
        double eyeLux = 0.0;
        for (int k = 0; k < lit.Count && k < Sighted; k++)
        {
            var lamp = All[lit[k].Index];
            Vector3 to = lamp.At - eye;
            float d = to.Length();
            // Stopped short of the fitting itself, which sits on the ceiling's or the arm's own face.
            bool sight = world == null || d < 0.1f
                         || !world.Any(eye, to / d, d - 0.1f, GeometryLayers.Physical, RayFaces.Both, ref accept);
            if (sight)
            {
                eyeLux += lit[k].Lux;
                if (seen.Count < Drawn) seen.Add(lamp);
            }
            else if (hidden.Count < Drawn) hidden.Add(lamp);
        }
        for (int k = 0; seen.Count < Drawn && k < hidden.Count; k++) seen.Add(hidden[k]);
        return new Lit(seen, eyeLux);
    }
}
