using System.Numerics;
using OpenFPS.Acoustics;
using OpenFPS.Materials;
using OpenFPS.Server.Systems;
using OpenFPS.Sound.Core;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>
/// A contact solved in time (docs/CONTACT_IN_TIME.md stages 1 and 2): a floor's profile is the same field every time at
/// its material's roughness, nothing sounds at rest, a bar rolled over rough concrete leaves the floor and lands, faster
/// is louder, the modes a solver drives are the drops' own, a board floor carries more of a drag than a slab, a slab on
/// the ground answers no more than stage 1's plate, and the board floor's fundamental is where real floors put it.
/// The level (section 10): a floor feels its finish and the thing its own face, a plate mode carries the whole plate,
/// a steel bar's ring goes into the floor it slides on, and Edwards et al.'s trolley rolls at its measured level.
/// </summary>
public class ContactSolverTests
{
    private static readonly ItemShape RoundBar = new(ItemShapeKind.Bar, new Vector3(1f, 0.025f, 0.025f));
    private static readonly ItemShape Block = new(ItemShapeKind.Block, new Vector3(0.2f, 0.2f, 0.2f));
    public ContactSolverTests() => AcousticRegistry.Initialize();

    private static MaterialProperties P(string name) => AcousticRegistry.GetProperties(name);

    // The builds the lab names: 16 mm boards on 38 x 235 mm joists at 400 mm over 4.2 m under a plasterboard
    // ceiling (Nightingale and Bosmans 1999, SR079); a 120 mm slab on the ground (Amick and Monteiro 2005); a
    // 200 mm suspended slab on 9 m; and stage 1's 2 m, 20 cm panel.
    private static FloorBuild WoodFloor()
        => FloorBuild.Joists(P("Wood"), span: 4.2f, spacing: 0.4f, joistWidth: 0.038f, joistDepth: 0.235f,
                             deckThickness: 0.016f, ceilingKgM2: 10f, structureLoss: 0.04f);

    private static FloorBuild GroundSlab()
        => FloorBuild.Slab(P("Concrete"), span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f);

    private static FloorBuild TrowelledSlab()
        => FloorBuild.Slab(P("Concrete"), span: 8f, width: 8f, thickness: 0.12f, FloorUnder.Ground, structureLoss: 0f,
                           finishRaMm: FloorBuild.TrowelledRaMm);

    private static FloorBuild StageOne(MaterialProperties material)
        => FloorBuild.Plate(material, width: 2f, height: 2f, thickness: 0.2f);

    private static ContactSolver Rolled(FloorBuild floor)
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
        var setup = new ContactSolver.Setup(P("Metal"), 3.85f, RoundBar, floor, across, touch, 0.0125f, 0f, 5);
        return new ContactSolver(setup, new SurfaceProfile(floor.Deck, 11), 0, 0, 0);
    }

    private static ContactSolver Dragged(FloorBuild floor)
    {
        var setup = new ContactSolver.Setup(P("Wood"), 2f, Block, floor, new[] { -0.05f, 0.05f },
                                            new[] { new Vector2(0.2f, 0.25f), new Vector2(0.2f, 0.75f) }, 0f, 0.2f, 5);
        return new ContactSolver(setup, new SurfaceProfile(floor.Deck, 11), 0, 0, 0);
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
        var rolled = Rolled(GroundSlab());
        var dragged = Dragged(WoodFloor());
        rolled.Roll(0f);
        dragged.Drag(0f);
        foreach (var (name, solver) in new[] { ("rolled on the slab", rolled), ("dragged on the board floor", dragged) })
        {
            var pcm = Play(solver, 0.5f);
            // 20 µPa at a metre is the threshold of hearing; a resting thing is far under it.
            Assert.True(Rms(pcm) < 2e-5, $"{name}: RMS {Rms(pcm):G3} Pa at rest");
        }
    }

    [Fact]
    public void A_bar_rolled_over_rough_concrete_hops_and_lands()
    {
        var solver = Rolled(GroundSlab());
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
        var slow = Rolled(GroundSlab());
        var fast = Rolled(GroundSlab());
        slow.Roll(0.25f);
        fast.Roll(1f);
        double quiet = Rms(Play(slow, 0.5f)), loud = Rms(Play(fast, 0.5f));
        Assert.True(loud > quiet * 1.4, $"{20 * Math.Log10(loud / quiet):F1} dB faster over slower");
    }

    [Fact]
    public void A_dragged_block_is_carried_along()
    {
        var solver = Dragged(GroundSlab());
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

    [Fact]
    public void A_board_floor_carries_more_of_a_drag_than_a_slab()
    {
        var board = Dragged(WoodFloor());
        var slab = Dragged(GroundSlab());
        board.Drag(0.5f);
        slab.Drag(0.5f);
        Play(board, 0.75f);
        Play(slab, 0.75f);
        double boardShare = Share(board.TakeSources()), slabShare = Share(slab.TakeSources());
        Assert.True(boardShare > slabShare + 4,
            $"board floor {boardShare:F1} dB over the thing, slab {slabShare:F1} dB");
    }

    [Fact]
    public void A_slab_on_the_ground_answers_no_more_than_stage_ones_plate()
    {
        var slab = Dragged(GroundSlab());
        var plate = Dragged(StageOne(P("Concrete")));
        slab.Drag(0.5f);
        plate.Drag(0.5f);
        Play(slab, 0.75f);
        Play(plate, 0.75f);
        double slabShare = Share(slab.TakeSources()), plateShare = Share(plate.TakeSources());
        // The ground's share of the level is no more than stage 1's plate's, and no more than 10 dB under it.
        Assert.True(slabShare <= plateShare + 0.5, $"slab on the ground {slabShare:F1} dB, stage 1's plate {plateShare:F1} dB");
        Assert.True(slabShare > plateShare - 10, $"slab on the ground {slabShare:F1} dB is more than 10 dB under stage 1's {plateShare:F1} dB");
    }

    [Fact]
    public void A_board_floor_fundamental_is_where_floors_are()
    {
        var build = WoodFloor();
        // Light-frame floors run 10 to 30 Hz (NRC, Control of Floor Vibration, 1999); SR079's 4.2 m floor is 11.6
        // to 15.3 Hz, and this build's 4.2 m joists with their deck and ceiling are near the lower end.
        Assert.InRange(build.FundamentalHz, 10f, 30f);
        // The board between 400 mm joists is the plate law's bay mode, the 100 to 300 Hz the 16 mm OSB deck puts it.
        Assert.InRange(build.DeckFundamentalHz, 100f, 300f);
        var modes = build.Modes(new[] { 0.2f, 0.4f, 0.6f, 0.8f }, 0.5f, seed: 7);
        Assert.NotEmpty(modes);
        Assert.InRange(modes[0].Hz, 10f, 30f);
    }

    [Fact]
    public void A_floor_feels_its_finish_and_the_thing_its_own_face()
    {
        // The same concrete broomed outdoors keeps the table's roughness; trowelled indoors it is the finish's.
        Assert.Equal(P("Concrete").RoughnessMm, GroundSlab().RoughnessMm);
        var trowelled = TrowelledSlab();
        Assert.Equal(FloorBuild.TrowelledRaMm, trowelled.RoughnessMm);
        Assert.Equal(1.25 * FloorBuild.TrowelledRaMm * 1e-3, new SurfaceProfile(trowelled, 7).RqMetres, 9);
        // A wooden face (Ra 10 µm) on it: the two summed in power.
        var wood = P("Wood");
        double both = Math.Sqrt(Math.Pow(FloorBuild.TrowelledRaMm, 2) + Math.Pow(wood.RoughnessMm, 2)) * 1e-3;
        Assert.Equal(1.25 * both, new SurfaceProfile(trowelled, wood, 7).RqMetres, 9);
    }

    [Fact]
    public void A_plate_mode_carries_the_whole_plate()
    {
        // A plate mode's shape is 2 sin sin, mean square one, so its modal mass is the whole plate's, as a joist's
        // sqrt 2 sin carries the whole joist. A quarter of it made every slab and deck four times too compliant.
        var slab = TrowelledSlab();
        float whole = P("Concrete").DensityKgM3 * 0.12f * 8f * 8f;
        var modes = slab.Modes(new[] { 0.2f, 0.5f, 0.8f }, slab.ContactAcross, seed: 3);
        Assert.NotEmpty(modes);
        Assert.All(modes, m => Assert.InRange(m.ModalMass, whole * 0.9999f, whole * 1.0001f));
    }

    [Fact]
    public void A_steel_bar_dragged_on_a_trowelled_slab_loses_its_ring_into_the_floor()
    {
        // Steel's own loss is 0.0002; what the floor takes from a thing resting on it is the drops' support loss. Without
        // it the bar's modes build up under the friction, 60 dB within this second and 86 dB in the lab's third; with
        // it the drag is about 34 dB.
        var floor = TrowelledSlab();
        var steel = P("Metal");
        var profile = new SurfaceProfile(floor, steel, 11);
        int lanes = (int)Math.Ceiling(0.025 / profile.CutoffMetres);
        var across = new float[lanes];
        var touch = new Vector2[lanes];
        for (int l = 0; l < lanes; l++)
        {
            float f = (l + 0.5f) / lanes;
            across[l] = (f - 0.5f) * 0.025f;
            touch[l] = new Vector2(0.2f, f);
        }
        var setup = new ContactSolver.Setup(steel, 4.9f, RoundBar, floor, across, touch, 0f, 1f, 5);
        var solver = new ContactSolver(setup, profile, 0, 0, 0);
        solver.Drag(0.5f);
        var pcm = Play(solver, 1.5f);
        double db = 20 * Math.Log10(Math.Max(1e-12, Rms(pcm.AsSpan(pcm.Length / 3))) / 2e-5);
        Assert.True(db < 47, $"a steel bar dragged on a trowelled slab: {db:F1} dB at 1 m");
    }

    [Fact]
    public void The_trolley_rolls_at_its_measured_level()
    {
        // Edwards, Chevillotte, Bécot, Jaouen and Totaro, arXiv:2105.04365 (2021), Tables 2 and 3: a smooth plastic
        // wheel, 50 mm radius and 35 mm wide, E 0.2 GPa, 1,428 kg/m3, their damping ratio 0.4, carrying half of 17 kg at 0.9 m/s
        // over a polished 100 mm slab 3 m square. Their measured normalised level below it, Fig. 9a, is about 70 dB.
        var wheel = P("Plastic");
        wheel.YoungsModulusGPa = 0.2f;
        wheel.TransverseModulusGPa = 0f;
        wheel.DensityKgM3 = 1428f;
        wheel.PoissonRatio = 0.3f;
        wheel.LossFactor = 0.8f;
        wheel.LossExponent = 0f;
        var slab = FloorBuild.Slab(P("Concrete"), span: 3f, width: 3f, thickness: 0.1f, FloorUnder.Air, structureLoss: 0f,
                                   finishRaMm: FloorBuild.TrowelledRaMm);
        var profile = new SurfaceProfile(slab, wheel, 11);
        int lanes = Math.Clamp((int)Math.Ceiling(0.035 / profile.CutoffMetres), 1, 16);
        var across = new float[lanes];
        var touch = new Vector2[lanes];
        for (int l = 0; l < lanes; l++)
        {
            float f = (l + 0.5f) / lanes;
            across[l] = (f - 0.5f) * 0.035f;
            touch[l] = new Vector2(f, 0.5f);
        }
        var shape = new ItemShape(ItemShapeKind.Block, new Vector3(0.1f, 0.1f, 0.035f));
        var setup = new ContactSolver.Setup(wheel, 8.5f, shape, slab, across, touch, 0.05f, 0f, 5);
        var solver = new ContactSolver(setup, profile, 0, 0, 0);
        solver.Roll(0.9f);
        Play(solver, 0.25f);
        solver.TakeSources();
        Play(solver, 1.5f);
        // Both faces' power over a sphere, Lw = Lp + 11; one face into the room below, -3; Ln = Lw - 10 log(A0 / 4)
        // with A0 = 10 m2; two wheels, +3.
        double ln = solver.TakeSources().Floor + 11 - 3 - 4 + 3;
        // Read off the plot to +/-2 dB; this slab's loss near 250 Hz is 0.24 against their measured 0.32, 1.2 dB.
        Assert.InRange(ln, 65, 75);
    }

    private static double Share((double Body, double Floor, double Whole) sources)
        => sources.Floor - 10 * Math.Log10(Math.Pow(10, sources.Body / 10) + Math.Pow(10, sources.Whole / 10));
}
