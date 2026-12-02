using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Server.Systems;
using OpenFPS.Sound.Core;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// A contact solved in time (docs/CONTACT_IN_TIME.md stage 1): a floor's profile is the same field every time at its
/// material's roughness, nothing sounds at rest, a bar rolled over rough concrete leaves the floor and lands, faster is
/// louder, and the modes a solver drives are the drops' own.
/// </summary>
public class ContactSolverTests
{
    private static readonly ItemShape RoundBar = new(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f));
    private static readonly ItemShape Block = new(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f));
    private static readonly ItemShape Panel = new(ItemShapeKind.Plate, new Vector3(
        DroppedThings.FloorPanelWidthMetres, DroppedThings.FloorPanelHeightMetres, DroppedThings.FloorPanelThicknessMetres));

    public ContactSolverTests() => AcousticRegistry.Initialize();

    private static MaterialProperties P(string name) => AcousticRegistry.GetProperties(name);

    private static ContactSolver Rolled(string floor)
    {
        const int lanes = 8;
        var across = new float[lanes];
        var touch = new Vector2[lanes];
        for (int l = 0; l < lanes; l++)
        {
            float f = (l + 0.5f) / lanes;
            across[l] = f - 0.5f;
            touch[l] = new Vector2(f, 0.5f);
        }
        var setup = new ContactSolver.Setup(P("Metal"), 3.85f, RoundBar, P(floor), Panel, across, touch, 0.0125f, 0f, 5);
        return new ContactSolver(setup, new SurfaceProfile(P(floor), 11), 0, 0, 0);
    }

    private static ContactSolver Dragged(string floor)
    {
        var setup = new ContactSolver.Setup(P("Wood"), 2f, Block, P(floor), Panel, new[] { -0.05f, 0.05f },
                                            new[] { new Vector2(0.2f, 0.25f), new Vector2(0.2f, 0.75f) }, 0f, 0.2f, 5);
        return new ContactSolver(setup, new SurfaceProfile(P(floor), 11), 0, 0, 0);
    }

    private static float[] Play(ContactSolver solver, float seconds)
    {
        var pcm = new float[(int)(seconds * ContactSolver.SampleRate)];
        solver.Render(pcm);
        return pcm;
    }

    private static double Rms(ReadOnlySpan<float> x)
    {
        double sum = 0;
        foreach (float v in x) sum += (double)v * v;
        return Math.Sqrt(sum / x.Length);
    }

    [Fact]
    public void A_floor_is_the_same_field_every_time_at_its_roughness()
    {
        var concrete = P("Concrete");
        var a = new SurfaceProfile(concrete, 7);
        var b = new SurfaceProfile(concrete, 7);
        var other = new SurfaceProfile(concrete, 8);
        double sum = 0, differs = 0;
        const int n = 20000;
        for (int i = 0; i < n; i++)
        {
            double x = i * 0.00731, y = i * 0.00419;
            double h = a.Height(x, y);
            Assert.Equal(h, b.Height(x, y));
            differs += Math.Abs(h - other.Height(x, y));
            sum += h * h;
        }
        Assert.True(differs > 0);
        Assert.Equal(1.25 * concrete.RoughnessMm * 1e-3, a.RqMetres, 9);
        // Everything below the cut-off is Rq; the longer waves above it add, but less than as much again.
        double rms = Math.Sqrt(sum / n);
        Assert.InRange(rms, 0.8 * a.RqMetres, 2 * a.RqMetres);
    }

    [Fact]
    public void Nothing_sounds_at_rest()
    {
        var rolled = Rolled("Concrete");
        var dragged = Dragged("Wood");
        rolled.Roll(0f);
        dragged.Drag(0f);
        foreach (var solver in new[] { rolled, dragged })
        {
            var pcm = Play(solver, 0.5f);
            // 20 µPa at a metre is the threshold of hearing; a resting thing is far under it.
            Assert.True(Rms(pcm) < 2e-5, $"RMS {Rms(pcm):G3} Pa at rest");
        }
    }

    [Fact]
    public void A_bar_rolled_over_rough_concrete_hops_and_lands()
    {
        var solver = Rolled("Concrete");
        solver.Roll(1f);
        var pcm = Play(solver, 0.5f);
        var (open, landings, newtons, rise, _) = solver.TakeCounts();
        Assert.All(pcm, v => Assert.True(float.IsFinite(v)));
        Assert.True(open > 0.2, $"off the floor {open:P0} of the time");
        Assert.True(landings > 10, $"{landings} landings");
        Assert.InRange(rise, 1e-4, 0.05);
        Assert.True(newtons > 3.85 * 9.8, $"peak {newtons:F0} N");
    }

    [Fact]
    public void Rolled_faster_is_louder()
    {
        var slow = Rolled("Concrete");
        var fast = Rolled("Concrete");
        slow.Roll(0.25f);
        fast.Roll(1f);
        double quiet = Rms(Play(slow, 0.5f)), loud = Rms(Play(fast, 0.5f));
        Assert.True(loud > quiet * 1.4, $"{20 * Math.Log10(loud / quiet):F1} dB faster over slower");
    }

    [Fact]
    public void A_dragged_block_is_carried_along()
    {
        var solver = Dragged("Concrete");
        solver.Drag(0.5f);
        var pcm = Play(solver, 0.5f);
        Assert.All(pcm, v => Assert.True(float.IsFinite(v)));
        Assert.InRange(solver.Motion.Along, 0.1, 0.35);
        Assert.True(Rms(pcm) > 2e-4, $"RMS {Rms(pcm):G3} Pa while dragged");
    }

    [Fact]
    public void A_driven_body_rings_at_the_drops_notes()
    {
        var steel = P("Metal");
        var free = ItemModes.Free(steel, RoundBar, 3.85f, seed: 3);
        var body = ItemModes.Body(steel, RoundBar, 3.85f, new[] { new Vector2(0.3f, 0.5f) }, seed: 3);
        Assert.NotEmpty(body);
        // The same laws: each driven mode is one of the free ones, give or take the 0.4 % irregularity each draws.
        foreach (var mode in body)
            Assert.Contains(free, m => Math.Abs(m.Hz / mode.Hz - 1) < 0.01);
        Assert.All(body, m => Assert.True(m.ModalMass > 0 && m.Loss > 0 && m.Shape.Length == 1));
    }
}
