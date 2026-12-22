using System.Numerics;
using OpenFPS.Client.Core;
using OpenFPS.Geometry;
using OpenFPS.Graphics;
using OpenFPS.Physics;
using Xunit;
using Xunit.Abstractions;
using static OpenFPS.Graphics.MeasuredBody;

namespace OpenFPS.Tests;

/// <summary>
/// The 48 ft dry van's picture body (docs/TRAILER.md section 5, stage 8): the box, posts, rails, roof bows,
/// fixed swing doors, lamps, conspicuity tape, landing gear, sliding tandem frame, liveries and wheels, all
/// inside the geometry's box and under the tractor's triangle budget.
/// </summary>
public class TrailerBodyTests
{
    private readonly ITestOutputHelper _out;
    public TrailerBodyTests(ITestOutputHelper output) => _out = output;

    private static TrailerBody.Built Built(int id = 0) => TrailerBody.Build(TrailerPicture.Figures, id);

    private static (Vector3 Min, Vector3 Max) Bounds(IEnumerable<Vector3> vertices)
    {
        var lo = new Vector3(float.MaxValue);
        var hi = new Vector3(float.MinValue);
        foreach (var v in vertices) { lo = Vector3.Min(lo, v); hi = Vector3.Max(hi, v); }
        return (lo, hi);
    }

    private static (Vector3 Min, Vector3 Max) AllBounds(TrailerBody.Built body)
        => Bounds(body.Mesh.Vertices.Concat(body.Parts.SelectMany(p => p.Shape.Vertices)));

    private static float CentreZ(TrailerBody.Piece piece) => piece.Shape.Vertices.Average(v => v.Z);
    private static float CentreX(TrailerBody.Piece piece) => piece.Shape.Vertices.Average(v => v.X);

    private static List<(Vector3 A, Vector3 B, Vector3 C)> TrianglesWithSlot(TrailerBody.Built body, Slot slot)
    {
        var tris = new List<(Vector3, Vector3, Vector3)>();
        for (int t = 0; t < body.Mesh.TriangleCount; t++)
        {
            if (body.Mesh.TriangleSurface[t] != (byte)slot) continue;
            int i = t * 3;
            tris.Add((body.Mesh.Vertices[body.Mesh.Indices[i]], body.Mesh.Vertices[body.Mesh.Indices[i + 1]],
                      body.Mesh.Vertices[body.Mesh.Indices[i + 2]]));
        }
        return tris;
    }

    [Fact]
    public void The_trailer_body_is_inside_the_geometry_box()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        var (lo, hi) = AllBounds(body);
        Assert.InRange(lo.X, -f.Width / 2f - 0.001f, -f.Width / 2f + 0.001f);
        Assert.InRange(hi.X, f.Width / 2f - 0.001f, f.Width / 2f + 0.001f);
        Assert.InRange(lo.Y, 0f, f.Underside - 0.10f);
        Assert.InRange(hi.Y, f.Height - 0.001f, f.Height + 0.001f);
        Assert.InRange(lo.Z, f.RearZ - 0.001f, f.RearZ + 0.001f);
        Assert.InRange(hi.Z, f.NoseZ - 0.001f, f.NoseZ + 0.001f);
        Assert.InRange(body.Mesh.BoundsMin.Y, f.Underside - 0.001f, f.Underside + 0.001f);
        Assert.InRange(body.Mesh.BoundsMax.Z, f.NoseZ - 0.03f, f.NoseZ - 0.01f);
        var slots = body.Mesh.TriangleSurface.Select(s => (Slot)s).ToHashSet();
        foreach (var slot in new[] { Slot.Panel, Slot.Stripe, Slot.Roof, Slot.Door, Slot.Trim })
            Assert.Contains(slot, slots);
        Assert.DoesNotContain("Glass", body.Materials);
    }

    [Fact]
    public void The_trailer_has_corner_posts_rails_and_24_inch_posts_and_roof_bows()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        var pieces = body.Parts;
        Assert.Equal(4, pieces.Count(p => p.Kind == TrailerBody.Kind.CornerPost));
        Assert.Equal(2, pieces.Count(p => p.Kind == TrailerBody.Kind.TopRail));
        Assert.Equal(2, pieces.Count(p => p.Kind == TrailerBody.Kind.BottomRail));
        var posts = pieces.Where(p => p.Kind == TrailerBody.Kind.SidePost).ToList();
        var ribs = pieces.Where(p => p.Kind == TrailerBody.Kind.RoofRib).ToList();
        int bays = (int)MathF.Round((f.NoseZ - f.RearZ) / 0.6096f);
        Assert.Equal(24, bays);
        Assert.Equal(bays - 1, posts.Count / 2);
        Assert.Equal(bays - 1, ribs.Count);
        var postZ = posts.Where(p => p.Side < 0).Select(CentreZ).Order().ToArray();
        var ribZ = ribs.Select(CentreZ).Order().ToArray();
        for (int k = 1; k < postZ.Length; k++)
            Assert.InRange(postZ[k] - postZ[k - 1], 0.6096f - 0.002f, 0.6096f + 0.002f);
        for (int k = 0; k < ribZ.Length; k++)
            Assert.InRange(ribZ[k], postZ[k] - 0.002f, postZ[k] + 0.002f);

        var top = pieces.Where(p => p.Kind == TrailerBody.Kind.TopRail).ToList();
        Assert.All(top, p => Assert.InRange(p.Shape.BoundsMin.Y, f.Height - 0.16f, f.Height - 0.14f));
        var bottom = pieces.Where(p => p.Kind == TrailerBody.Kind.BottomRail).ToList();
        Assert.All(bottom, p => Assert.InRange(p.Shape.BoundsMin.Y, f.Underside - 0.001f, f.Underside + 0.001f));

        // The roof skin and its bows have a shallow crown: higher at the centre than at the eaves, and the bows
        // reach the geometry's 13 ft 6 in height.
        var roofTris = TrianglesWithSlot(body, Slot.Roof);
        var roofVerts = roofTris.SelectMany(t => new[] { t.A, t.B, t.C }).ToList();
        float centreY = roofVerts.Where(v => MathF.Abs(v.X) < 0.05f).Max(v => v.Y);
        float edgeY = roofVerts.Where(v => MathF.Abs(v.X) > f.Width / 2f - 0.10f).Max(v => v.Y);
        Assert.True(centreY > edgeY + 0.015f, $"roof crown: centre {centreY}, edge {edgeY}");
        Assert.All(ribs, p => Assert.InRange(p.Shape.BoundsMax.Y, f.Height - 0.03f, f.Height + 0.001f));
        Assert.Equal(f.Height, ribs.Max(p => p.Shape.BoundsMax.Y), 3);
    }

    [Fact]
    public void The_front_wall_has_upper_marker_lamps()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        var lamps = body.Parts.Where(p => p.Kind == TrailerBody.Kind.FrontMarker).ToList();
        Assert.Equal(5, lamps.Count);
        Assert.All(lamps, l =>
        {
            Assert.Equal(Slot.Indicator, l.Slot);
            Assert.InRange(l.Shape.BoundsMax.Z, f.NoseZ - 0.001f, f.NoseZ + 0.001f);
            Assert.InRange(l.Shape.BoundsMin.Y, f.Height - 0.27f, f.Height - 0.21f);
        });
        var xs = lamps.Select(CentreX).Order().Select(x => MathF.Round(x, 2)).ToArray();
        Assert.Equal(new[] { -(f.Width / 2f - 0.20f), -0.24f, 0f, 0.24f, f.Width / 2f - 0.20f }
                         .Select(x => MathF.Round(x, 2)).ToArray(), xs);
    }

    [Fact]
    public void The_rear_doors_are_two_fixed_swing_doors_with_hinges_lock_rods_and_handles()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        float rearFace = f.RearZ + 0.03f;
        float doorHalf = f.Width / 2f - 0.10f;
        float doorTop = f.Height - 0.12f;
        var doorTris = TrianglesWithSlot(body, Slot.Door);
        Assert.NotEmpty(doorTris);
        Assert.All(doorTris, t =>
        {
            Assert.All(new[] { t.A, t.B, t.C }, v =>
            {
                Assert.InRange(v.Z, rearFace - 0.001f, rearFace + 0.001f);
                Assert.InRange(v.Y, f.DeckHeight - 0.001f, doorTop + 0.001f);
                Assert.InRange(v.X, -doorHalf - 0.001f, doorHalf + 0.001f);
            });
        });
        Assert.Contains(doorTris, t => (t.A.X + t.B.X + t.C.X) / 3f < -0.5f);
        Assert.Contains(doorTris, t => (t.A.X + t.B.X + t.C.X) / 3f > 0.5f);
        Assert.DoesNotContain(doorTris, t => MathF.Abs((t.A.X + t.B.X + t.C.X) / 3f) < 0.01f);

        Assert.Equal(8, body.Parts.Count(p => p.Kind == TrailerBody.Kind.DoorHinge));
        Assert.Equal(4, body.Parts.Count(p => p.Kind == TrailerBody.Kind.LockRod));
        Assert.Equal(8, body.Parts.Count(p => p.Kind == TrailerBody.Kind.LockKeeper));
        Assert.Equal(4, body.Parts.Count(p => p.Kind == TrailerBody.Kind.DoorHandle));
        Assert.True(body.Parts.Count(p => p.Kind == TrailerBody.Kind.DoorSeal) >= 6);
        Assert.Equal(4, body.Parts.Count(p => p.Kind == TrailerBody.Kind.DoorRetainer));
        Assert.All(body.Parts.Where(p => p.Kind is TrailerBody.Kind.DoorHinge or TrailerBody.Kind.LockRod
                    or TrailerBody.Kind.LockKeeper or TrailerBody.Kind.DoorHandle or TrailerBody.Kind.DoorSeal
                    or TrailerBody.Kind.DoorRetainer),
            p => Assert.InRange(p.Shape.BoundsMin.Z, f.RearZ - 0.001f, f.RearZ + 0.05f));
    }

    [Fact]
    public void The_rear_lamps_underride_guard_and_plate_are_at_the_back()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        var tail = body.Parts.Where(p => p.Kind == TrailerBody.Kind.TailLamp).ToList();
        Assert.Equal(7, tail.Count);
        Assert.All(tail, p =>
        {
            Assert.Equal(Slot.TailLamp, p.Slot);
            Assert.InRange(p.Shape.BoundsMin.Z, f.RearZ - 0.001f, f.RearZ + 0.03f);
            Assert.InRange(p.Shape.BoundsMax.Z, f.RearZ - 0.001f, f.RearZ + 0.031f);
        });
        var turn = body.Parts.Where(p => p.Kind == TrailerBody.Kind.TurnLamp).ToList();
        Assert.Equal(2, turn.Count);
        Assert.All(turn, p => Assert.Equal(Slot.Indicator, p.Slot));
        var reverse = body.Parts.Where(p => p.Kind == TrailerBody.Kind.ReverseLamp).ToList();
        Assert.Equal(2, reverse.Count);
        Assert.All(reverse, p => Assert.Equal(Slot.HeadLamp, p.Slot));
        var rearReflectors = body.Parts.Where(p => p.Kind == TrailerBody.Kind.Reflector
                                                   && p.Shape.BoundsMin.Z <= f.RearZ + 0.01f).ToList();
        Assert.Equal(2, rearReflectors.Count);
        Assert.All(rearReflectors, p => Assert.InRange(MathF.Abs(CentreX(p)), f.Width / 2f - 0.53f, f.Width / 2f - 0.51f));

        var guard = Assert.Single(body.Parts, p => p.Kind == TrailerBody.Kind.UnderrideGuard);
        Assert.InRange(guard.Shape.BoundsMax.Z, f.RearZ + 0.10f, f.RearZ + 0.30f);
        Assert.InRange(guard.Shape.BoundsMin.Y, 0.40f, 0.50f);
        Assert.InRange(guard.Shape.BoundsMax.Y, f.Underside - 0.01f, f.Underside + 0.01f);
        Assert.True(guard.Shape.BoundsMax.X - guard.Shape.BoundsMin.X > 1.9f);
        Assert.Equal(Slot.Chrome, guard.Slot);

        var plate = Assert.Single(body.Parts, p => p.Kind == TrailerBody.Kind.Plate);
        Assert.Equal(Slot.Plate, plate.Slot);
        Assert.InRange(plate.Shape.BoundsMin.Z, f.RearZ - 0.001f, f.RearZ + 0.01f);
        Assert.Single(body.Parts, p => p.Kind == TrailerBody.Kind.PlateFrame);
        var deck = Assert.Single(body.Parts, p => p.Kind == TrailerBody.Kind.DeckEdge);
        Assert.Equal(Slot.Floor, deck.Slot);
        Assert.InRange(deck.Shape.BoundsMax.Y, f.DeckHeight - 0.001f, f.DeckHeight + 0.001f);
    }

    [Fact]
    public void The_side_markers_and_conspicuity_tape_follow_fmvss_108_placement()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        var markers = body.Parts.Where(p => p.Kind == TrailerBody.Kind.SideMarker).ToList();
        Assert.Equal(6, markers.Count);
        foreach (int side in new[] { -1, 1 })
        {
            var on = markers.Where(p => p.Side == side).OrderBy(CentreZ).ToList();
            Assert.Equal(3, on.Count);
            Assert.InRange(CentreZ(on[0]), f.RearZ + 0.79f, f.RearZ + 0.81f);
            Assert.InRange(CentreZ(on[1]), -0.001f, 0.001f);
            Assert.InRange(CentreZ(on[2]), f.NoseZ - 0.81f, f.NoseZ - 0.79f);
            Assert.Equal(Slot.TailLamp, on[0].Slot);
            Assert.Equal(Slot.Indicator, on[1].Slot);
            Assert.Equal(Slot.Indicator, on[2].Slot);
            Assert.All(on, p => Assert.InRange(MathF.Abs(CentreX(p)), f.Width / 2f - 0.02f, f.Width / 2f));
        }
        Assert.Equal(6, body.Parts.Count(p => p.Kind == TrailerBody.Kind.Reflector));

        var tape = body.Parts.Where(p => p.Kind == TrailerBody.Kind.ConspicuityTape).ToList();
        Assert.Equal(6, tape.Count);
        float tapeY0 = f.Underside + 0.07f, tapeY1 = tapeY0 + 0.0508f;
        foreach (int side in new[] { -1, 1 })
        {
            var on = tape.Where(p => p.Side == side).ToList();
            Assert.Equal(2, on.Count);
            Assert.Contains(on, p => p.Slot == Slot.TailLamp);
            Assert.Contains(on, p => p.Slot == Slot.Plate);
            Assert.All(on, p =>
            {
                Assert.All(p.Shape.Vertices, v =>
                {
                    Assert.InRange(v.X, side * f.Width / 2f - 0.001f, side * f.Width / 2f + 0.001f);
                    Assert.InRange(v.Y, tapeY0 - 0.001f, tapeY1 + 0.001f);
                });
            });
            int redSegments = on.Single(p => p.Slot == Slot.TailLamp).Shape.TriangleCount / 2;
            int whiteSegments = on.Single(p => p.Slot == Slot.Plate).Shape.TriangleCount / 2;
            Assert.True(redSegments + whiteSegments >= 40, "conspicuity tape runs most of the 48 ft flank");
            Assert.InRange(Math.Abs(redSegments - whiteSegments), 0, 1);
        }
        var rearTape = tape.Where(p => p.Side == 0).ToList();
        Assert.Equal(2, rearTape.Count);
        Assert.Contains(rearTape, p => p.Slot == Slot.TailLamp);
        Assert.Contains(rearTape, p => p.Slot == Slot.Plate);
        Assert.All(rearTape, p => Assert.All(p.Shape.Vertices, v =>
        {
            Assert.InRange(v.Z, f.RearZ - 0.001f, f.RearZ + 0.001f);
            Assert.InRange(v.Y, tapeY0 - 0.001f, tapeY1 + 0.001f);
        }));
    }

    [Fact]
    public void The_landing_gear_is_raised_and_the_tandem_frame_sits_on_the_geometrys_axles()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        var legs = body.Parts.Where(p => p.Kind == TrailerBody.Kind.LandingGear).ToList();
        Assert.Equal(2, legs.Count);
        Assert.All(legs, p =>
        {
            Assert.InRange(CentreZ(p), f.LandingGearZ - 0.001f, f.LandingGearZ + 0.001f);
            Assert.InRange(MathF.Abs(CentreX(p)), 0.40f, 0.50f);
        });
        var feet = body.Parts.Where(p => p.Kind == TrailerBody.Kind.LandingGearFoot).ToList();
        Assert.Equal(2, feet.Count);
        Assert.All(feet, p => Assert.InRange(p.Shape.BoundsMin.Y, 0.85f, 0.95f));
        Assert.Single(body.Parts, p => p.Kind == TrailerBody.Kind.LandingGearCrank);
        var gear = body.Parts.Where(p => p.Kind is TrailerBody.Kind.LandingGear or TrailerBody.Kind.LandingGearFoot
            or TrailerBody.Kind.LandingGearCrank);
        Assert.All(gear, p => Assert.True(p.Shape.BoundsMin.Y >= 0.85f, "landing gear stays raised while hitched"));

        Assert.Equal(2, body.Parts.Count(p => p.Kind == TrailerBody.Kind.FrameRail));
        Assert.Equal(2, body.Parts.Count(p => p.Kind == TrailerBody.Kind.SliderRail));
        Assert.True(body.Parts.Count(p => p.Kind == TrailerBody.Kind.Crossmember) >= 5);
        Assert.Equal(4, body.Parts.Count(p => p.Kind == TrailerBody.Kind.LeafSpring));
        Assert.Equal(8, body.Parts.Count(p => p.Kind == TrailerBody.Kind.SpringHanger));
        Assert.Equal(4, body.Parts.Count(p => p.Kind == TrailerBody.Kind.Shock));
        var axles = body.Parts.Where(p => p.Kind == TrailerBody.Kind.AxleTube).OrderBy(CentreZ).ToList();
        Assert.Equal(2, axles.Count);
        Assert.InRange(CentreZ(axles[0]), f.TandemAxleRearZ - 0.001f, f.TandemAxleRearZ + 0.001f);
        Assert.InRange(CentreZ(axles[1]), f.TandemAxleForwardZ - 0.001f, f.TandemAxleForwardZ + 0.001f);
        Assert.All(axles, p => Assert.InRange(p.Shape.BoundsMin.Y, f.TyreRadius - 0.06f, f.TyreRadius + 0.06f));
        var flaps = body.Parts.Where(p => p.Kind == TrailerBody.Kind.MudFlap).ToList();
        Assert.Equal(2, flaps.Count);
        Assert.All(flaps, p =>
        {
            Assert.Equal(Slot.Rubber, p.Slot);
            Assert.InRange(MathF.Abs(CentreX(p)), f.WheelTrack / 2f - 0.001f, f.WheelTrack / 2f + 0.001f);
            Assert.True(CentreZ(p) < f.TandemAxleRearZ - f.TyreRadius, "mud flap hangs behind the rear tandem tyre");
            Assert.InRange(p.Shape.BoundsMin.Y, 0.20f, 0.24f);
        });
    }

    [Fact]
    public void The_kingpin_sits_under_the_fifth_wheel_recess_and_over_the_tractors_fifth_wheel()
    {
        var body = Built();
        var f = TrailerPicture.Figures;
        var kingpin = Assert.Single(body.Parts, p => p.Kind == TrailerBody.Kind.Kingpin);
        Assert.InRange(CentreX(kingpin), -0.001f, 0.001f);
        Assert.InRange(CentreZ(kingpin), f.KingpinZ - 0.001f, f.KingpinZ + 0.001f);
        Assert.InRange(kingpin.Shape.BoundsMin.Y, f.FifthWheelHeight - 0.11f, f.FifthWheelHeight - 0.09f);
        Assert.InRange(kingpin.Shape.BoundsMax.Y, f.FifthWheelHeight - 0.001f, f.FifthWheelHeight + 0.001f);
        Assert.Contains(body.Mesh.Vertices, v => MathF.Abs(v.Y - f.FifthWheelHeight) < 0.001f
                                                && MathF.Abs(v.X) <= 0.56f
                                                && MathF.Abs(v.Z - f.KingpinZ) <= 0.66f);

        var follower = new TrailerFollower();
        var state = new TrailerFollowerState();
        var pose = follower.Reset(ref state, new TractorPose(new Vector3(10f, 0f, 20f), 0f));
        Assert.Equal(TrailerGeometry.TractorKingpinZ, pose.Centre.Z + CentreZ(kingpin) - 20f, 3);
        Assert.Equal(pose.Kingpin.Z, pose.Centre.Z + CentreZ(kingpin), 3);
    }

    [Fact]
    public void The_trailer_stays_under_the_tractors_triangle_budget()
    {
        var body = Built();
        _out.WriteLine($"trailer triangles: shell {body.Mesh.TriangleCount}, parts {body.PartTriangles}, total {body.Triangles}");
        Assert.True(body.PartTriangles <= 4600, $"trailer parts {body.PartTriangles} over the tractor's 4600 cap");
        Assert.True(body.Triangles <= 21212, $"trailer total {body.Triangles} over the tractor's 21212 baseline");
    }

    [Fact]
    public void The_trailer_liveries_are_white_aluminium_and_a_coloured_stripe_by_id()
    {
        var names = Enumerable.Range(1, 600).Select(TrailerBody.LiveryNameFor).ToList();
        Assert.Equal(new[] { "fleet blue stripe", "natural aluminium", "trailer white" },
                     names.Distinct().Order().ToArray());
        _out.WriteLine($"liveries over 600 ids: white {names.Count(n => n == "trailer white")}, "
                     + $"aluminium {names.Count(n => n == "natural aluminium")}, "
                     + $"blue stripe {names.Count(n => n == "fleet blue stripe")}");
        Assert.InRange(names.Count(n => n == "trailer white") / 600f, 0.45f, 0.65f);
        Assert.InRange(names.Count(n => n == "natural aluminium") / 600f, 0.20f, 0.40f);
        Assert.InRange(names.Count(n => n == "fleet blue stripe") / 600f, 0.08f, 0.22f);
        int whiteId = Enumerable.Range(1, 600).First(id => TrailerBody.LiveryNameFor(id) == "trailer white");
        int aluminiumId = Enumerable.Range(1, 600).First(id => TrailerBody.LiveryNameFor(id) == "natural aluminium");
        int stripeId = Enumerable.Range(1, 600).First(id => TrailerBody.LiveryNameFor(id) == "fleet blue stripe");
        Assert.Equal(TrailerBody.LiveryNameFor(stripeId), TrailerBody.LiveryNameFor(stripeId));

        uint panel = 1u << (int)Slot.Panel, door = 1u << (int)Slot.Door, roof = 1u << (int)Slot.Roof;
        uint stripe = 1u << (int)Slot.Stripe, floor = 1u << (int)Slot.Floor;
        string PaintOf(TrailerBody.Built body, uint surface)
            => body.Coats.Single(c => (c.Surfaces & surface) != 0).Paint.Name;

        var white = Built(whiteId);
        Assert.Equal("trailer white", white.LiveryName);
        Assert.Equal("fleet white", PaintOf(white, panel));
        Assert.Equal("fleet white", PaintOf(white, door));
        Assert.Equal("fleet white", PaintOf(white, roof));
        Assert.Equal("fleet white", PaintOf(white, stripe));

        var aluminium = Built(aluminiumId);
        Assert.Equal("natural aluminium", aluminium.LiveryName);
        Assert.Equal("bare aluminium", PaintOf(aluminium, panel));
        Assert.Equal("bare aluminium", PaintOf(aluminium, stripe));

        var coloured = Built(stripeId);
        Assert.Equal("fleet blue stripe", coloured.LiveryName);
        Assert.Equal("fleet blue", PaintOf(coloured, panel));
        Assert.Equal("fleet blue", PaintOf(coloured, door));
        Assert.Equal("fleet blue", PaintOf(coloured, roof));
        Assert.Equal("fleet white", PaintOf(coloured, stripe));

        foreach (var body in new[] { white, aluminium, coloured })
        {
            Assert.Equal(0u, body.PopularSlots);
            Assert.DoesNotContain(body.Coats, c => (c.Surfaces & floor) != 0);
            Assert.Equal("Wood", body.Materials[(int)Slot.Floor]);
            Assert.Equal("Steel", body.Materials[(int)Slot.Chrome]);
            Assert.Equal("Rubber", body.Materials[(int)Slot.Rubber]);
            Assert.Equal("Plastic", body.Materials[(int)Slot.TailLamp]);
            Assert.Equal("Plastic", body.Materials[(int)Slot.HeadLamp]);
            Assert.Equal("Plastic", body.Materials[(int)Slot.Indicator]);
            Assert.Equal("Plastic", body.Materials[(int)Slot.Glass]);
            Assert.All(body.Materials, m => Assert.Contains(m, new[] { "Aluminum", "Wood", "Steel", "Rubber", "Plastic" }));
            Assert.NotNull(body.Rims);
            Assert.All(body.Rims!, r => Assert.Equal(RimKind.Budd, r.Kind));
            Assert.Contains(body.Rims!, r => r.Paint.Name == "chrome");
            Assert.Contains(body.Rims!, r => r.Paint.Name == "wheel silver");
            Assert.All(body.Rims!, r => Assert.Equal("chrome", r.TrimPaint.Name));
        }
    }
}
