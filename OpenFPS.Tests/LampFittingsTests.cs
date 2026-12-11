using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Common;
using OpenFPS.Graphics;
using Xunit;

namespace OpenFPS.Tests;

/// <summary>The drawn arms, lanterns and panels the lamps hang in (docs/GRAPHICS.md 7.1): where they stand, what their
/// lenses glow at, and that they come and go with the photocell.</summary>
public class LampFittingsTests
{
    private static readonly Vector3 Column = new(0.18f, 9f, 0.18f);

    private static LampField.Fixture Pole(int id, Vector3 at, Quaternion turn)
        => new(id, "street_light", at, turn, Column);

    private static Vector3 World(LampFittings.Fitting f, Part p) => f.At + Vector3.Transform(p.At, f.Turn);

    [Fact]
    public void A_street_lights_lens_hangs_at_the_lamp_over_the_arms_end_facing_down()
    {
        var turn = Quaternion.CreateFromAxisAngle(Vector3.UnitY, MathF.PI / 2f);
        var at = new Vector3(10f, 4.5f, -3f);
        var field = LampField.From(new[] { Pole(7, at, turn) });
        var lamp = Assert.Single(field.All);
        var fitting = Assert.Single(field.Fittings);
        var lens = Assert.Single(fitting.On, p => p.Kind == PartKind.Lamp);
        var arm = fitting.On[0];
        // The lens is a flat plate under the lamp's point, a few millimetres clear of it, facing down along its axis.
        var centre = World(fitting, lens);
        Assert.Equal(lamp.At.X, centre.X, 3);
        Assert.Equal(lamp.At.Z, centre.Z, 3);
        Assert.InRange(centre.Y - lamp.At.Y, 0f, 0.02f);
        Assert.True(lens.Size.Y < lens.Size.X && lens.Size.Y < lens.Size.Z);
        Assert.Equal(-1f, lamp.Axis.Y);
        Assert.Equal(Quaternion.Identity, lens.Turn);
        // The point is the mounting height over the floor under the column's foot (the pole's centre is half its height up).
        Assert.Equal(Lamps.MainStreet.MountingMetres, lamp.At.Y - (at.Y - Column.Y / 2f), 3);
        // The arm runs from over the column to the lens's middle, the overhang out.
        float reach = Lamps.MainStreet.OverhangMetres;
        Assert.Equal(reach, arm.At.Z + arm.Size.Z / 2f, 3);
        Assert.True(arm.At.Z - arm.Size.Z / 2f < 0f);
        Assert.Equal(reach, lens.At.Z, 3);
    }

    [Fact]
    public void A_lenss_luminance_is_its_fittings_candela_over_its_face()
    {
        var field = LampField.From(new[] { Pole(1, Vector3.Zero, Quaternion.Identity) });
        var lens = Assert.Single(field.Fittings[0].On, p => p.Kind == PartKind.Lamp);
        var street = Lamps.MainStreet;
        float area = lens.Size.X * lens.Size.Z;
        Assert.Equal(0.18f, area, 4);
        Assert.Equal((float)(street.Fitting.Candela / area), lens.Luminance, 1);
        // 14 500 lm in a 60/75 degree cone is about 3 980 cd, so about 22 000 cd/m2 over 0.18 m2.
        Assert.InRange(lens.Luminance, 21_000f, 23_000f);
        Assert.Equal(CarLights.Luminance((float)street.Fitting.Candela, area), lens.Luminance);
        // The same law for a residential lantern, over its own smaller lens.
        var side = LampFittings.Of(2, "street_light_residential", Vector3.Zero, Quaternion.Identity, new Vector3(0.18f, 7.5f, 0.18f))!;
        var sideLens = Assert.Single(side.On, p => p.Kind == PartKind.Lamp);
        Assert.Equal(LampFittings.Luminance(Lamps.SideStreet.Fitting, Lamps.SideStreet.LensWidthMetres * Lamps.SideStreet.LensLengthMetres),
                     sideLens.Luminance);
    }

    [Fact]
    public void An_unlit_lens_has_no_glow_and_a_panels_luminance_follows_the_same_law()
    {
        var field = LampField.From(new[] { Pole(1, Vector3.Zero, Quaternion.Identity) });
        var off = Assert.Single(field.Fittings[0].Off, p => p.Kind == PartKind.Lamp);
        Assert.Equal(0f, off.Luminance);
        Assert.All(field.Fittings[0].Off.Where(p => p.Kind != PartKind.Lamp), p => Assert.Equal(0f, p.Luminance));

        var room = LampFittings.Of(3, "lights_office", Vector3.Zero, Quaternion.Identity, new Vector3(6f, 3f, 6f))!;
        var diffusers = room.On.Where(p => p.Kind == PartKind.Lamp).ToArray();
        Assert.Equal(Lamps.Layout(Lamps.InstallationOf("lights_office")!, new Vector3(6f, 3f, 6f)).Count, diffusers.Length);
        float side = Lamps.PanelMetres - 2f * LampFittings.PanelFrameMetres;
        Assert.All(diffusers, d =>
        {
            Assert.Equal((float)(Lamps.Panel.Candela / (side * side)), d.Luminance, 0);
            // Facing down under the ceiling: the plate sits just above the lamp's point, which is the panel's underside.
            Assert.True(d.Size.Y < 0.01f);
        });
        Assert.All(room.Off.Where(p => p.Kind == PartKind.Lamp), d => Assert.Equal(0f, d.Luminance));
    }

    [Fact]
    public void The_picture_draws_a_street_lights_head_by_its_photocell_and_only_near()
    {
        var snap = new WorldSnapshot();
        var graphics = new ClientGraphicsSystem(new LocalPlayerState());
        graphics.UseLamps(LampField.From(new[]
        {
            Pole(5, new Vector3(0f, 4.5f, 20f), Quaternion.Identity),
            Pole(6, new Vector3(0f, 4.5f, 900f), Quaternion.Identity),
        }));
        graphics.FittingLight(100_000.0, morning: false);
        var day = Assert.Single(graphics.BodiesOf(snap, -1, Vector3.Zero));
        Assert.Equal(LampFittings.BodyId(5), day.Id);
        Assert.Equal(0f, Assert.Single(day.Parts!, p => p.Kind == PartKind.Lamp).Luminance);

        graphics.FittingLight(0.1, morning: false);
        var night = Assert.Single(graphics.BodiesOf(snap, -1, Vector3.Zero));
        Assert.True(Assert.Single(night.Parts!, p => p.Kind == PartKind.Lamp).Luminance > 10_000f);
        // The parts are the fitting's own, built once: nothing is made again each frame.
        Assert.Same(night.Parts, Assert.Single(graphics.BodiesOf(snap, -1, Vector3.Zero)).Parts);
    }
}
